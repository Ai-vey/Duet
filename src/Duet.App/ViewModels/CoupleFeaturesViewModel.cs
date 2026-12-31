using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Maui.Media;
using CommunityToolkit.Maui.Storage;
using CommunityToolkit.Mvvm.Input;
using Duet.App.Services;
using Duet.Shared.Contracts;
using Duet.Shared.Crypto;

namespace Duet.App.ViewModels;

/// <summary>Парные фичи: общие списки, годовщины, стрики, объятия, дайджест и капсула года.</summary>
public partial class CoupleFeaturesViewModel(DuetApi api, RealtimeService realtime) : ObservableObject
{
    public ObservableCollection<SharedListDto> Lists { get; } = [];
    public ObservableCollection<SharedListItemDto> Items { get; } = [];
    public ObservableCollection<AnniversaryCountdownDto> Countdowns { get; } = [];
    public ObservableCollection<StreakDto> Streaks { get; } = [];
    public ObservableCollection<YearCapsuleSummaryDto> Capsules { get; } = [];

    [ObservableProperty] private SharedListDto? selectedList;
    [ObservableProperty] private string newItemText = "";
    [ObservableProperty] private HugStatsDto? hugStats;
    [ObservableProperty] private WeeklyDigestDto? digest;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? status;
    [ObservableProperty] private bool isBusy;

    private bool _attached;
    private bool _suppressSelection;
    private int _loading;
    private bool _reloadRequested;

    public string HugSummary => HugStats is null
        ? "Отправьте первое объятие ♡"
        : $"Всего {HugStats.TotalCount} · вы {HugStats.SentByMe} · партнёр {HugStats.ReceivedFromPartner}";
    public string StreakSummary => Streaks.Count == 0 ? "—" :
        string.Join(" · ", Streaks.Select(s => s.Kind switch
        {
            "hugs" => $"Объятия: {s.CurrentCount} дн. (рекорд {s.BestCount})",
            "messages" => $"Чат: {s.CurrentCount} дн. (рекорд {s.BestCount})",
            "joint_tasks" => $"Вместе: {s.CurrentCount} дн. (рекорд {s.BestCount})",
            _ => $"{s.Kind}: {s.CurrentCount}"
        }));
    public string DigestSummary => Digest is null ? "Дайджест ещё не сформирован" :
        $"{Digest.Highlight} · сообщений {Digest.MessageCount}, задач {Digest.TaskCompletedCount}, объятий {Digest.HugCount}";

    public void Init()
    {
        if (_attached) return;
        _attached = true;
        realtime.CoupleFeaturesChanged += OnFeaturesChanged;
    }

    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        realtime.CoupleFeaturesChanged -= OnFeaturesChanged;
    }

    private void OnFeaturesChanged() => MainThread.BeginInvokeOnMainThread(() => _ = UiGuard.RunAsync(LoadAllAsync));

    private static void OnUi(Action action) => MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(action));

    public async Task LoadAllAsync()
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
                await LoadAllCoreAsync();
                if (!_reloadRequested) break;
            }
        }
        finally { Volatile.Write(ref _loading, 0); }
    }

    private async Task LoadAllCoreAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var lists = await api.ListSharedListsAsync() ?? [];
            var countdowns = await api.GetCountdownAsync() ?? [];
            var streaks = await api.GetStreaksAsync() ?? [];
            var hugStats = await api.GetHugStatsAsync();
            var digest = await api.GetCurrentDigestAsync();
            var capsules = await api.ListCapsulesAsync() ?? [];
            var previousId = SelectedList?.Id;
            var selected = lists.FirstOrDefault(l => l.Id == previousId) ?? lists.FirstOrDefault();
            OnUi(() =>
            {
                _suppressSelection = true;
                Lists.Clear();
                foreach (var l in lists) Lists.Add(l);
                SelectedList = selected;

                Countdowns.Clear();
                foreach (var c in countdowns) Countdowns.Add(c);

                Streaks.Clear();
                foreach (var s in streaks) Streaks.Add(s);

                Capsules.Clear();
                foreach (var c in capsules) Capsules.Add(c);
                _suppressSelection = false;
            });
            HugStats = hugStats;
            Digest = digest;
            OnPropertyChanged(nameof(HugSummary));
            OnPropertyChanged(nameof(StreakSummary));
            OnPropertyChanged(nameof(DigestSummary));
            await LoadItemsAsync(lists.Count == 0 ? null : selected?.Id);
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }

    partial void OnSelectedListChanged(SharedListDto? value)
    {
        if (!_suppressSelection) _ = UiGuard.RunAsync(() => LoadItemsAsync(value?.Id));
    }

    public Task LoadItemsAsync() => LoadItemsAsync(SelectedList?.Id);

    private async Task LoadItemsAsync(Guid? listId)
    {
        try
        {
            var items = listId is null ? [] : await api.ListSharedListItemsAsync(listId.Value) ?? [];
            OnUi(() =>
            {
                Items.Clear();
                foreach (var i in items) Items.Add(i);
            });
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task CreateListAsync()
    {
        if (Shell.Current is null) return;
        var title = await Shell.Current.DisplayPromptAsync("Новый список", "Название (покупки, вишлист…):",
            accept: "Создать", cancel: "Отмена", maxLength: 128);
        if (string.IsNullOrWhiteSpace(title)) return;
        try
        {
            var created = await api.CreateSharedListAsync(new SharedListUpsertDto(title, "🛒", "#A5B4FC"));
            if (created is not null) { Lists.Add(created); SelectedList = created; }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task DeleteListAsync(SharedListDto list)
    {
        if (Shell.Current is null) return;
        if (!await Shell.Current.DisplayAlertAsync("Удалить список?", list.Title, "Удалить", "Отмена")) return;
        try
        {
            await api.DeleteSharedListAsync(list.Id);
            Lists.Remove(list);
            if (SelectedList?.Id == list.Id) SelectedList = Lists.FirstOrDefault();
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task AddItemAsync()
    {
        if (SelectedList is null || string.IsNullOrWhiteSpace(NewItemText)) return;
        try
        {
            var item = await api.AddSharedListItemAsync(SelectedList.Id,
                new SharedListItemCreateDto(Guid.NewGuid(), NewItemText.Trim(), Items.Count));
            if (item is not null) { Items.Add(item); NewItemText = ""; }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task ToggleItemAsync(SharedListItemDto item)
    {
        if (SelectedList is null) return;
        try
        {
            var updated = await api.UpdateSharedListItemAsync(SelectedList.Id, item.Id,
                new SharedListItemUpdateDto(null, !item.Checked, null, item.Version));
            if (updated is not null)
            {
                OnUi(() =>
                {
                    var idx = Items.IndexOf(item);
                    if (idx >= 0 && idx < Items.Count) Items[idx] = updated;
                });
            }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task DeleteItemAsync(SharedListItemDto item)
    {
        if (SelectedList is null) return;
        try
        {
            await api.DeleteSharedListItemAsync(SelectedList.Id, item.Id);
            Items.Remove(item);
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task SendHugAsync()
    {
        try
        {
            await api.SendHugAsync(new HugCreateDto(Guid.NewGuid(), "Обнимаю ♡"));
            try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); }
            catch (Exception) { /* вибрация отключена или недоступна */ }
            Status = "Объятие отправлено партнёру ♡";
            await LoadAllAsync();
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task CreateCapsuleAsync()
    {
        if (Shell.Current is null) return;
        var password = await Shell.Current.DisplayPromptAsync("Капсула года",
            "Придумайте пароль для шифрования архива (он не отправляется на сервер):",
            accept: "Зашифровать", cancel: "Отмена", keyboard: Keyboard.Text);
        if (string.IsNullOrEmpty(password) || password.Length < 8)
        {
            Error = "Пароль капсулы должен быть не короче 8 символов.";
            return;
        }
        IsBusy = true;
        try
        {
            var year = DateTime.UtcNow.Year;
            var export = new
            {
                year,
                createdAtUtc = DateTimeOffset.UtcNow,
                lists = await api.ListSharedListsAsync() ?? [],
                countdowns = await api.GetCountdownAsync() ?? [],
                streaks = await api.GetStreaksAsync() ?? [],
                digest = await api.GetCurrentDigestAsync()
            };
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(export, Json.Options);
            var encrypted = CapsuleCrypto.Seal(plaintext, password);
            var sha = Convert.ToHexString(await SHA256.HashDataAsync(new MemoryStream(encrypted)));
            var created = await api.CreateCapsuleAsync(new YearCapsuleCreateDto(year, encrypted, sha));
            if (created is not null)
            {
                Capsules.Insert(0, new YearCapsuleSummaryDto(created.Id, created.CoupleId, created.Year,
                    created.Sha256, created.SizeBytes, created.CreatedBy, created.CreatedAt, created.HotPurgedAt));
                await Shell.Current.DisplayAlertAsync("Капсула создана",
                    "Архив зашифрован на устройстве. Сохраните пароль — восстановить архив без него нельзя.", "Понятно");
            }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ExportCapsuleAsync(YearCapsuleSummaryDto capsule)
    {
        if (Shell.Current is null) return;
        var password = await Shell.Current.DisplayPromptAsync("Открыть капсулу", "Пароль капсулы:",
            accept: "Открыть", cancel: "Отмена", keyboard: Keyboard.Text);
        if (string.IsNullOrEmpty(password)) return;
        try
        {
            var full = await api.GetCapsuleAsync(capsule.Id);
            if (full is null) return;
            var plain = CapsuleCrypto.Open(full.EncryptedArchive, password);
            var path = Path.Combine(FileSystem.CacheDirectory, $"duet-capsule-{capsule.Year}.json");
            await File.WriteAllBytesAsync(path, plain);
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = $"Капсула {capsule.Year}",
                File = new ShareFile(path)
            });
        }
        catch (System.Security.Cryptography.CryptographicException) { Error = "Неверный пароль капсулы."; }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task PurgeHotAsync(YearCapsuleSummaryDto capsule)
    {
        if (Shell.Current is null) return;
        var yes = await Shell.Current.DisplayAlertAsync("Очистить горячее хранилище?",
            $"Сообщения и медиафайлы за {capsule.Year} год будут удалены с сервера. «Капсула года» и планировщик останутся. Продолжить?",
            "Да, очистить", "Отмена");
        if (!yes) return;
        try
        {
            var result = await api.PurgeHotAsync(capsule.Id, confirm: true);
            if (result is not null)
            {
                var idx = Capsules.IndexOf(capsule);
                if (idx >= 0) Capsules[idx] = result;
                Status = $"Горячее хранилище за {capsule.Year} год очищено.";
            }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }
}
