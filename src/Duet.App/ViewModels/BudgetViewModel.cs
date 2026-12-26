using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Duet.App.Services;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

/// <summary>Строка журнала трат с готовыми подписями для отображения.</summary>
public sealed class ExpenseItem(
    ExpenseDto expense, bool isMine, string? authorName,
    string dateText, string amountText, string subtitle)
{
    public ExpenseDto Expense { get; } = expense;
    public bool IsMine { get; } = isMine;
    public string AuthorText { get; } = isMine ? "Вы" : authorName ?? "Партнёр";
    public string DateText { get; } = dateText;
    public string AmountText { get; } = amountText;
    public string Subtitle { get; } = subtitle;
}

/// <summary>Журнал трат пары в рублях и статистика за выбранный месяц.</summary>
public partial class BudgetViewModel(DuetApi api, SessionStore session, RealtimeService realtime) : ObservableObject
{
    private int _loading;
    private bool _reloadRequested;
    private bool _attached;

    public ObservableCollection<ExpenseItem> Expenses { get; } = [];
    public ObservableCollection<ExpenseCategoryTotalDto> Categories { get; } = [];

    [ObservableProperty] private int selectedYear = DateTime.Today.Year;
    [ObservableProperty] private int selectedMonth = DateTime.Today.Month;
    [ObservableProperty] private string amountText = "";
    [ObservableProperty] private string categoryText = "";
    [ObservableProperty] private string noteText = "";
    [ObservableProperty] private DateTime expenseDate = DateTime.Today;
    [ObservableProperty] private decimal monthTotal;
    [ObservableProperty] private int monthCount;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? status;

    public string MonthLabel => new DateTime(SelectedYear, SelectedMonth, 1).ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    public string MonthTotalText => $"{MonthTotal:N2} ₽";

    partial void OnSelectedYearChanged(int value) => OnPropertyChanged(nameof(MonthLabel));
    partial void OnSelectedMonthChanged(int value) => OnPropertyChanged(nameof(MonthLabel));

    public void Init()
    {
        if (_attached) return;
        _attached = true;
        realtime.BudgetChanged += OnBudgetChanged;
    }

    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        realtime.BudgetChanged -= OnBudgetChanged;
    }

    private void OnBudgetChanged() => MainThread.BeginInvokeOnMainThread(() => _ = UiGuard.RunAsync(LoadAsync));

    /// <summary>Один полёт за раз: частые SignalR-тиклы не перерисовывают список параллельно.</summary>
    public async Task LoadAsync()
    {
        if (Interlocked.Exchange(ref _loading, 1) == 1)
        {
            _reloadRequested = true;
            return;
        }
        try
        {
            while (true)
            {
                _reloadRequested = false;
                IsBusy = true;
                try
                {
                    var list = await api.ListExpensesAsync(SelectedYear, SelectedMonth);
                    var summary = await api.GetExpenseSummaryAsync(SelectedYear, SelectedMonth);
                    var me = session.Me;
                    var meName = me?.DisplayName;
                    var items = (list ?? []).Select(e =>
                    {
                        var isMine = e.CreatedBy == me?.Id;
                        var category = string.IsNullOrWhiteSpace(e.Category) ? "Без категории" : e.Category.Trim();
                        var subtitle = string.IsNullOrWhiteSpace(e.Note) ? category : $"{category} · {e.Note.Trim()}";
                        return new ExpenseItem(e, isMine, meName,
                            e.SpentOn.ToString("dd.MM.yyyy", CultureInfo.CurrentCulture),
                            $"{e.Amount:N2} ₽", subtitle);
                    }).ToList();
                    MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
                    {
                        Expenses.Clear();
                        foreach (var item in items) Expenses.Add(item);
                        Categories.Clear();
                        foreach (var cat in summary?.Categories ?? []) Categories.Add(cat);
                        MonthTotal = summary?.Total ?? 0m;
                        MonthCount = summary?.Count ?? 0;
                        OnPropertyChanged(nameof(MonthTotalText));
                    }));
                }
                catch (ApiException ex) { Error = ex.Message; }
                catch (Exception) { Error = "Нет связи с сервером."; }
                finally { IsBusy = false; }
                if (!_reloadRequested) break;
            }
        }
        finally { Interlocked.Exchange(ref _loading, 0); }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        var raw = AmountText?.Trim().Replace(',', '.');
        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            Error = "Введите сумму в рублях больше нуля.";
            return;
        }
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        Error = null;
        try
        {
            var dto = new ExpenseCreateDto(Guid.NewGuid(), amount,
                string.IsNullOrWhiteSpace(CategoryText) ? null : CategoryText.Trim(),
                string.IsNullOrWhiteSpace(NoteText) ? null : NoteText.Trim(),
                DateOnly.FromDateTime(ExpenseDate));
            var created = await api.CreateExpenseAsync(dto);
            if (created is null) { Error = "Не удалось сохранить трату."; return; }
            AmountText = "";
            NoteText = "";
            if (created.SpentOn.Year != SelectedYear || created.SpentOn.Month != SelectedMonth)
            {
                SelectedYear = created.SpentOn.Year;
                SelectedMonth = created.SpentOn.Month;
            }
            Status = "Трата добавлена";
            await LoadAsync();
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером — трата не сохранена."; }
    }

    [RelayCommand]
    private async Task DeleteAsync(ExpenseDto expense)
    {
        if (Shell.Current is null) return;
        var yes = await Shell.Current.DisplayAlertAsync("Удалить трату?",
            $"Запись на {expense.Amount:N2} ₽ исчезнет у вас и у партнёра.", "Удалить", "Отмена");
        if (!yes) return;
        try
        {
            await api.DeleteExpenseAsync(expense.Id);
            Status = "Трата удалена";
            await LoadAsync();
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task PreviousMonthAsync()
    {
        var d = new DateTime(SelectedYear, SelectedMonth, 1).AddMonths(-1);
        SelectedYear = d.Year;
        SelectedMonth = d.Month;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task NextMonthAsync()
    {
        var d = new DateTime(SelectedYear, SelectedMonth, 1).AddMonths(1);
        SelectedYear = d.Year;
        SelectedMonth = d.Month;
        await LoadAsync();
    }
}
