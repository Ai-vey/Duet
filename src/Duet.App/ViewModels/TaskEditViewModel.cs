using Duet.App.Services;
using Duet.Shared.Contracts;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.App.ViewModels;

/// <summary>Создание/редактирование задачи, включая подзадачи и напоминания.</summary>
public partial class TaskEditViewModel(LocalCache cache, DuetApi api) : ObservableObject, IQueryAttributable
{
    public static readonly AssigneeMode[] ModeOptions = [AssigneeMode.Self, AssigneeMode.Partner, AssigneeMode.Joint];
    public static readonly TaskPriority[] PriorityOptions = [TaskPriority.Low, TaskPriority.Normal, TaskPriority.High, TaskPriority.Urgent];
    public AssigneeMode[] AssigneeModes => ModeOptions;
    public TaskPriority[] Priorities => PriorityOptions;

    private Guid _id;
    private Guid? _parentTaskId;
    private long _version;
    private TaskStatus _status = TaskStatus.Todo;
    private string? _rrule;
    private IReadOnlyList<DateTimeOffset>? _exdates;

    [ObservableProperty] private string title = "";
    [ObservableProperty] private string? description;
    [ObservableProperty] private AssigneeMode assigneeMode;
    [ObservableProperty] private TaskPriority priority = TaskPriority.Normal;
    [ObservableProperty] private bool hasDueDate;
    [ObservableProperty] private DateTime dueDate = DateTime.Today;
    [ObservableProperty] private TimeSpan dueTime = new(18, 0, 0);
    [ObservableProperty] private bool isAllDay;
    [ObservableProperty] private string reminderOffsets = "-15";
    [ObservableProperty] private bool isNew = true;
    [ObservableProperty] private int subtaskCount;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("parent", out var parent) && Guid.TryParse(parent?.ToString(), out var parentId))
            _parentTaskId = parentId;

        if (!query.TryGetValue("id", out var raw) || !Guid.TryParse(raw?.ToString(), out _id)) return;
        _ = UiGuard.RunAsync(() => LoadAsync(_id));
    }

    private async Task LoadAsync(Guid id)
    {
        var tasks = await cache.GetTasksAsync();
        var task = tasks.FirstOrDefault(x => x.Id == id);
        if (task is null) return;
        MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
        {
            IsNew = false;
            Title = task.Title;
            Description = task.Description;
            AssigneeMode = task.AssigneeMode;
            Priority = task.Priority;
            _status = task.Status;
            _rrule = task.Rrule;
            _exdates = task.RecurrenceExdates;
            _parentTaskId = task.ParentTaskId;
            _version = task.Version;
            HasDueDate = task.DueAt is not null;
            if (task.DueAt is { } due)
            {
                DueDate = due.ToLocalTime().DateTime.Date;
                DueTime = due.ToLocalTime().DateTime.TimeOfDay;
            }
            IsAllDay = task.IsAllDay;
            ReminderOffsets = string.Join(", ", task.Reminders.Select(r => r.OffsetMinutes));
            SubtaskCount = tasks.Count(x => x.ParentTaskId == id);
        }));
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsBusy) return;
        if (string.IsNullOrWhiteSpace(Title)) { Error = "Укажите название задачи."; return; }

        IsBusy = true;
        Error = null;
        try
        {
            var offset = TimeZoneInfo.Local.GetUtcOffset(DueDate + DueTime);
            DateTimeOffset? due = HasDueDate
                ? new DateTimeOffset(DueDate.Date + (IsAllDay ? TimeSpan.Zero : DueTime), offset)
                : null;
            var reminders = ParseReminders(ReminderOffsets);
            var dto = new TaskUpsertDto(
                Guid.NewGuid(), AssigneeMode, _parentTaskId, Title.Trim(),
                string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                _status, Priority, due?.ToUniversalTime(), IsAllDay, _rrule, _exdates, reminders,
                IsNew ? null : _version);

            var saved = IsNew
                ? await api.CreateTaskAsync(dto)
                : await api.UpdateTaskAsync(_id, dto);
            if (saved is null) { Error = "Не удалось сохранить задачу."; return; }

            await cache.UpsertTaskAsync(saved);
            await UiGuard.NavigateAsync("..");
        }
        catch (ApiException ex)
        {
            Error = ex.Code == ProblemCodes.ConflictVersion
                ? "Конфликт версий: задача изменена партнёром. Обновите и повторите."
                : ex.Message;
        }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (IsNew || IsBusy || Shell.Current is null) return;
        var confirm = await Shell.Current.DisplayAlertAsync("Удалить задачу?", Title, "Удалить", "Отмена");
        if (!confirm) return;
        IsBusy = true;
        try
        {
            await api.DeleteTaskAsync(_id);
            await cache.MarkTaskDeletedAsync(_id);
            await UiGuard.NavigateAsync("..");
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private Task AddSubtaskAsync() => UiGuard.NavigateAsync($"taskedit?parent={_id}");

    private static IReadOnlyList<ReminderDto> ParseReminders(string raw) =>
        raw.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var m) ? (int?)m : null)
            .Where(x => x is not null)
            .Select(x => new ReminderDto(null, x!.Value))
            .ToList();
}
