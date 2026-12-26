using Duet.App.Services;
using Duet.Shared.Contracts;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.App.ViewModels;

/// <summary>Список задач: кеш SQLite + дельта-синхронизация, отметка выполнения (joint — по обоим).</summary>
public partial class TasksViewModel(
    LocalCache cache, SyncService sync, DuetApi api, RealtimeService realtime) : ObservableObject
{
    private IReadOnlyList<TaskDto> _all = [];

    public ObservableCollection<TaskDto> Tasks { get; } = [];

    public int OpenCount => _all.Count(t => t.Status != TaskStatus.Done);

    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool showDone;
    [ObservableProperty] private string? error;

    public TasksViewModel Init()
    {
        sync.Changed += OnChanged;
        realtime.PlannerChanged += OnChanged;
        return this;
    }

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(async () =>
        await UiGuard.RunAsync(LoadAsync, ex => Error = "Не удалось обновить задачи."));

    partial void OnShowDoneChanged(bool value) => Render();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            if (!await sync.PullAsync())
                Error = "Нет связи с сервером — показаны кешированные данные.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Error = "Нет связи с сервером — показаны кешированные данные.";
            System.Diagnostics.Debug.WriteLine($"Обновление задач: {ex.Message}");
            await UiGuard.RunAsync(LoadAsync);
        }
        finally { IsBusy = false; }
    }

    public async Task LoadAsync()
    {
        _all = await cache.GetTasksAsync();
        Render();
    }

    private void Render()
    {
        var items = _all
            .Where(t => ShowDone || t.Status != TaskStatus.Done)
            .OrderBy(t => t.Status == TaskStatus.Done)
            .ThenBy(t => t.DueAt ?? DateTimeOffset.MaxValue)
            .ThenByDescending(t => t.Priority)
            .ToList();
        Tasks.Clear();
        foreach (var item in items) Tasks.Add(item);
        OnPropertyChanged(nameof(OpenCount));
    }

    [RelayCommand]
    private async Task ToggleCompleteAsync(TaskDto task)
    {
        Error = null;
        try
        {
            var updated = task.Status == TaskStatus.Done
                ? await api.ReopenTaskAsync(task.Id)
                : await api.CompleteTaskAsync(task.Id);
            if (updated is not null)
            {
                await cache.UpsertTaskAsync(updated);
                await LoadAsync();
            }
        }
        catch (ApiException ex)
        {
            Error = ex.Code == ProblemCodes.ConflictVersion
                ? "Задача уже изменена партнёром — обновите список."
                : ex.Message;
            await sync.PullAsync();
            await LoadAsync();
        }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private Task OpenEditAsync(TaskDto task) => UiGuard.NavigateAsync($"taskedit?id={task.Id}");

    [RelayCommand]
    private Task NewTaskAsync() => UiGuard.NavigateAsync("taskedit");
}
