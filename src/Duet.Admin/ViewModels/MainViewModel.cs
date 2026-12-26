using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Duet.Admin.Services;
using Duet.Shared.Contracts;

namespace Duet.Admin.ViewModels;

public enum AdminSection { Dashboard, Users, Sessions, Quotas, Storage, Logs, Backups }

public sealed partial class MainViewModel(AdminClient client) : ObservableObject
{
    [ObservableProperty] private string serverUrl = client.ServerUrl;
    [ObservableProperty] private string login = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private bool isSignedIn;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? status;
    [ObservableProperty] private AdminSection section = AdminSection.Dashboard;
    [ObservableProperty] private AdminDashboardDto? dashboard;
    [ObservableProperty] private bool backupEnabled = true;
    [ObservableProperty] private int backupHour = 3;
    [ObservableProperty] private string quotaBytesText = "";
    [ObservableProperty] private string pushReason = "admin_broadcast";
    [ObservableProperty] private string? resetResultText;

    public ObservableCollection<AdminUserDto> Users { get; } = [];
    public ObservableCollection<AdminSessionDto> Sessions { get; } = [];
    public ObservableCollection<AdminCoupleQuotaDto> Quotas { get; } = [];
    public ObservableCollection<AdminStorageItemDto> Storage { get; } = [];
    public ObservableCollection<AdminLogDto> Logs { get; } = [];

    public bool IsDarkTheme => App.IsDark;
    public string ThemeLabel => App.IsDark ? "☀ Светлая" : "☾ Тёмная";
    public string SectionName => Section.ToString();

    public string DbSizeText => Dashboard is null ? "—" : $"{Dashboard.DbSizeBytes / 1024.0 / 1024.0:F1} МБ";
    public string MediaText => Dashboard is null ? "—" : FormatBytes(Dashboard.MediaBytes);
    public string GrowthText => Dashboard is null ? "—" : $"+{FormatBytes(Dashboard.MediaGrowthWeekBytes)} за неделю";
    public string DeadTupleText => Dashboard is null ? "—" : $"{Dashboard.DeadTuplePct:F1}%";
    public string SmartText => Dashboard?.Smart is null
        ? "SMART-отчёт не загружен: запустите infra/smart-check.ps1 до записи на диск."
        : Dashboard.Smart.Alert
            ? $"SMART-АЛЕРТ: {Dashboard.Smart.Model} · 05={Dashboard.Smart.ReallocatedSectors} C5={Dashboard.Smart.PendingSectors} C6={Dashboard.Smart.UncorrectableSectors} · {Dashboard.Smart.PowerOnHours} ч"
            : $"SMART в норме · {Dashboard.Smart.Model} · {Dashboard.Smart.PowerOnHours} ч · парковок {Dashboard.Smart.LoadUnloadCycles}";
    public bool HasSmartAlert => Dashboard?.Smart is null || Dashboard.Smart.Alert;

    public IReadOnlyList<KeyValuePair<string, long>> MetricCards =>
        Dashboard is null ? [] :
        [
            new("Участники", Dashboard.Counts.GetValueOrDefault("users")),
            new("Пары", Dashboard.Counts.GetValueOrDefault("couples")),
            new("Активные пары", Dashboard.Counts.GetValueOrDefault("active_couples")),
            new("Задачи", Dashboard.Counts.GetValueOrDefault("tasks")),
            new("События", Dashboard.Counts.GetValueOrDefault("events")),
            new("Сообщения", Dashboard.Counts.GetValueOrDefault("messages")),
            new("Файлы", Dashboard.Counts.GetValueOrDefault("attachments")),
            new("Онлайн", Dashboard.OnlineUsers)
        ];

    [RelayCommand]
    private async Task SignInAsync()
    {
        Error = Status = null;
        IsBusy = true;
        try
        {
            client.SaveServerUrl(ServerUrl);
            await client.LoginAsync(Login.Trim(), Password);
            IsSignedIn = true;
            Password = "";
            await RefreshAsync();
            Status = "Вход выполнен · доступны только метрики и метаданные";
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void SignOut()
    {
        client.Logout();
        IsSignedIn = false;
        Dashboard = null;
        Status = "Вы вышли из админки";
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        App.ToggleTheme();
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeLabel));
    }

    [RelayCommand]
    private void Navigate(string? target)
    {
        if (Enum.TryParse<AdminSection>(target, true, out var parsed))
        {
            Section = parsed;
            OnPropertyChanged(nameof(SectionName));
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!client.IsAuthenticated) return;
        IsBusy = true;
        Error = null;
        try
        {
            Dashboard = await client.DashboardAsync();
            var users = await client.UsersAsync();
            var sessions = await client.SessionsAsync();
            var quotas = await client.QuotasAsync();
            var storage = await client.StorageAsync();
            var logs = await client.LogsAsync();
            var (enabled, hour) = await client.BackupScheduleAsync();
            BackupEnabled = enabled;
            BackupHour = hour;
            Replace(Users, users);
            Replace(Sessions, sessions);
            Replace(Quotas, quotas);
            Replace(Storage, storage);
            Replace(Logs, logs);
            if (Quotas.Count > 0 && string.IsNullOrWhiteSpace(QuotaBytesText))
                QuotaBytesText = Quotas[0].QuotaBytes.ToString();
            NotifyDashboard();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task BackupNowAsync()
    {
        Error = Status = null;
        IsBusy = true;
        try { Status = $"Бэкап создан: {await client.BackupNowAsync()}"; }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task SaveScheduleAsync()
    {
        Error = Status = null;
        try
        {
            await client.SetBackupScheduleAsync(BackupEnabled, BackupHour);
            Status = $"Расписание сохранено: {BackupHour:00}:00 UTC, включено={BackupEnabled}";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SendPushAsync()
    {
        Error = Status = null;
        try
        {
            await client.BroadcastPushAsync(PushReason.Trim());
            Status = "Data-only tickle отправлен (без текста и содержимого)";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task RevokeSessionAsync(AdminSessionDto? item)
    {
        if (item is null) return;
        Error = Status = null;
        try
        {
            await client.RevokeSessionAsync(item.TokenId);
            Status = $"Сессия {item.Login} отозвана";
            await RefreshAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveQuotaAsync(AdminCoupleQuotaDto? item)
    {
        if (item is null || !long.TryParse(QuotaBytesText.Trim(), out var bytes) || bytes <= 0)
        {
            Error = "Укажите квоту в байтах (целое число > 0).";
            return;
        }
        Error = Status = null;
        try
        {
            await client.SetQuotaAsync(item.CoupleId, bytes);
            Status = $"Квота пары обновлена: {FormatBytes(bytes)}";
            await RefreshAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    [RelayCommand]
    private async Task ResetPasswordAsync(AdminUserDto? item)
    {
        if (item is null) return;
        Error = ResetResultText = null;
        try
        {
            var res = await client.ResetPasswordAsync(item.Id);
            ResetResultText = $"{item.Login}: временный пароль {res.TemporaryPassword}\n{res.Warning}";
            Status = "Пароль сброшен, все сессии отозваны";
        }
        catch (Exception ex) { Error = ex.Message; }
    }

    public static string FormatBytes(long bytes)
    {
        double v = bytes;
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return $"{v:F1} {units[i]}";
    }

    partial void OnDashboardChanged(AdminDashboardDto? value) => NotifyDashboard();

    private void NotifyDashboard()
    {
        OnPropertyChanged(nameof(DbSizeText));
        OnPropertyChanged(nameof(MediaText));
        OnPropertyChanged(nameof(GrowthText));
        OnPropertyChanged(nameof(DeadTupleText));
        OnPropertyChanged(nameof(SmartText));
        OnPropertyChanged(nameof(HasSmartAlert));
        OnPropertyChanged(nameof(MetricCards));
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var x in items) target.Add(x);
    }
}
