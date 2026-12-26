using Duet.App.Services;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

/// <summary>Создание/редактирование события (без статуса выполнения).</summary>
public partial class EventEditViewModel(LocalCache cache, DuetApi api) : ObservableObject, IQueryAttributable
{
    private Guid _id;
    private long _version;
    private IReadOnlyList<DateTimeOffset>? _exdates;

    [ObservableProperty] private string title = "";
    [ObservableProperty] private string? description;
    [ObservableProperty] private DateTime startDate = DateTime.Today;
    [ObservableProperty] private TimeSpan startTime = new(18, 0, 0);
    [ObservableProperty] private bool isAllDay;
    [ObservableProperty] private string? location;
    [ObservableProperty] private bool repeatYearly;
    [ObservableProperty] private bool isNew = true;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("date", out var rawDate) && DateTime.TryParse(rawDate?.ToString(), out var date))
            StartDate = date;

        if (!query.TryGetValue("id", out var raw) || !Guid.TryParse(raw?.ToString(), out _id)) return;
        _ = UiGuard.RunAsync(() => LoadAsync(_id));
    }

    private async Task LoadAsync(Guid id)
    {
        var evt = (await cache.GetEventsAsync()).FirstOrDefault(x => x.Id == id);
        if (evt is null) return;
        MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
        {
            IsNew = false;
            Title = evt.Title;
            Description = evt.Description;
            Location = evt.Location;
            IsAllDay = evt.IsAllDay;
            RepeatYearly = evt.Rrule?.Contains("FREQ=YEARLY", StringComparison.OrdinalIgnoreCase) == true;
            _exdates = evt.RecurrenceExdates;
            _version = evt.Version;
            var local = evt.StartAt.ToLocalTime().DateTime;
            StartDate = local.Date;
            StartTime = local.TimeOfDay;
        }));
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsBusy) return;
        if (string.IsNullOrWhiteSpace(Title)) { Error = "Укажите название события."; return; }
        IsBusy = true;
        Error = null;
        try
        {
            var offset = TimeZoneInfo.Local.GetUtcOffset(StartDate + StartTime);
            var start = new DateTimeOffset(StartDate.Date + (IsAllDay ? TimeSpan.Zero : StartTime), offset);
            var dto = new EventUpsertDto(
                Guid.NewGuid(), Title.Trim(), string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                start.ToUniversalTime(), null, IsAllDay, string.IsNullOrWhiteSpace(Location) ? null : Location.Trim(),
                RepeatYearly ? "FREQ=YEARLY" : null, _exdates, IsNew ? null : _version);

            var saved = IsNew ? await api.CreateEventAsync(dto) : await api.UpdateEventAsync(_id, dto);
            if (saved is null) { Error = "Не удалось сохранить событие."; return; }

            await cache.UpsertEventAsync(saved);
            await UiGuard.NavigateAsync("..");
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (IsNew || IsBusy || Shell.Current is null) return;
        if (!await Shell.Current.DisplayAlertAsync("Удалить событие?", Title, "Удалить", "Отмена")) return;
        IsBusy = true;
        try
        {
            await api.DeleteEventAsync(_id);
            await cache.MarkEventDeletedAsync(_id);
            await UiGuard.NavigateAsync("..");
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }
}
