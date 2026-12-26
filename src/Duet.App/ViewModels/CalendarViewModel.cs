using Duet.App.Services;
using Duet.Shared;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

public sealed partial class CalendarDay(DateTime date) : ObservableObject
{
    public DateTime Date { get; } = date.Date;
    public int Day => Date.Day;
    public bool IsCurrentMonth { get; init; }
    public bool IsToday => Date == DateTime.Today;
    [ObservableProperty] private bool isSelected;
    [ObservableProperty] private int eventCount;
}

public sealed record CalendarEventItem(EventDto Event, string TimeLabel, DateTime Date);

/// <summary>Месячная сетка календаря и список событий выбранного дня.</summary>
public partial class CalendarViewModel(LocalCache cache, SyncService sync, RealtimeService realtime) : ObservableObject
{
    private IReadOnlyList<EventDto> _events = [];

    public ObservableCollection<CalendarDay> Days { get; } = [];
    public ObservableCollection<CalendarEventItem> DayEvents { get; } = [];

    [ObservableProperty] private string monthLabel = "";
    [ObservableProperty] private CalendarDay? selectedDay;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;

    private DateTime _firstVisibleDay;

    public CalendarViewModel Init()
    {
        sync.Changed += OnChanged;
        realtime.PlannerChanged += OnChanged;
        return this;
    }

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        try { await LoadAsync(); }
        catch (Exception ex) { Error = "Не удалось обновить календарь."; System.Diagnostics.Debug.WriteLine($"Календарь: {ex.Message}"); }
    });

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            if (!await sync.PullAsync()) Error = "Нет связи с сервером — показаны кешированные данные.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Error = "Нет связи с сервером — показаны кешированные данные.";
            System.Diagnostics.Debug.WriteLine($"Обновление календаря: {ex.Message}");
            try { await LoadAsync(); } catch (Exception inner) { System.Diagnostics.Debug.WriteLine($"Кеш календаря: {inner.Message}"); }
        }
        finally { IsBusy = false; }
    }

    public async Task LoadAsync()
    {
        _events = await cache.GetEventsAsync();
        var month = SelectedDay?.Date ?? DateTime.Today;
        BuildMonth(new DateTime(month.Year, month.Month, 1));
    }

    private void BuildMonth(DateTime firstOfMonth)
    {
        MonthLabel = firstOfMonth.ToString("MMMM yyyy");
        _firstVisibleDay = StartOfWeek(firstOfMonth);
        var from = _firstVisibleDay;
        var to = from.AddDays(41);
        var counts = new Dictionary<DateTime, int>();
        foreach (var evt in _events)
            foreach (var occurrence in RruleExpander.Occurrences(evt, from, to))
                counts[occurrence] = counts.GetValueOrDefault(occurrence) + 1;

        Days.Clear();
        for (var i = 0; i < 42; i++)
        {
            var date = from.AddDays(i);
            Days.Add(new CalendarDay(date)
            {
                IsCurrentMonth = date.Month == firstOfMonth.Month,
                IsSelected = date == (SelectedDay?.Date ?? DateTime.Today),
                EventCount = counts.GetValueOrDefault(date)
            });
        }
        var selected = Days.FirstOrDefault(d => d.Date == (SelectedDay?.Date ?? DateTime.Today))
            ?? Days.First(d => d.IsCurrentMonth);
        SelectDay(selected);
    }

    [RelayCommand]
    private void SelectDay(CalendarDay day)
    {
        if (SelectedDay is not null) SelectedDay.IsSelected = false;
        SelectedDay = day;
        day.IsSelected = true;

        DayEvents.Clear();
        foreach (var evt in _events)
        {
            var localStart = evt.StartAt.ToLocalTime().DateTime;
            foreach (var occurrence in RruleExpander.Occurrences(evt, day.Date, day.Date))
            {
                var label = evt.IsAllDay
                    ? "Весь день"
                    : localStart.Date == evt.StartAt.ToLocalTime().DateTime.Date
                        ? localStart.ToString("HH:mm")
                        : evt.StartAt.ToLocalTime().ToString("HH:mm");
                DayEvents.Add(new CalendarEventItem(evt, label, occurrence));
            }
        }
    }

    [RelayCommand]
    private void PrevMonth() => MoveMonth(-1);

    [RelayCommand]
    private void NextMonth() => MoveMonth(1);

    private void MoveMonth(int delta)
    {
        var date = (SelectedDay?.Date ?? DateTime.Today).AddMonths(delta);
        BuildMonth(new DateTime(date.Year, date.Month, 1));
    }

    [RelayCommand]
    private void Today() => BuildMonth(DateTime.Today);

    [RelayCommand]
    private Task NewEventAsync() => UiGuard.NavigateAsync($"eventedit?date={(SelectedDay?.Date ?? DateTime.Today):yyyy-MM-dd}");

    [RelayCommand]
    private Task EditEventAsync(CalendarEventItem item) =>
        UiGuard.NavigateAsync($"eventedit?id={item.Event.Id}");

    private static DateTime StartOfWeek(DateTime date) =>
        date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
