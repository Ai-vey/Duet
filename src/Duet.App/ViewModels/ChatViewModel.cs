using CommunityToolkit.Maui.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Duet.App.Pages;
using Duet.App.Services;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

/// <summary>Отображаемая строка чата с признаком «моё сообщение» и превью вложения.</summary>
public sealed class ChatMessageItem : ObservableObject
{
    public ChatMessageItem(MessageDto message, bool isMine, string? body, string time,
        bool hasAttachment, bool isPinned, bool hasReactions)
    {
        Message = message;
        IsMine = isMine;
        Body = body;
        Time = time;
        HasAttachment = hasAttachment;
        IsPinned = isPinned;
        HasReactions = hasReactions;
    }

    public MessageDto Message { get; }
    public bool IsMine { get; }
    public string? Body { get; }
    public string Time { get; }
    public bool HasAttachment { get; }
    public bool IsPinned { get; }
    public bool HasReactions { get; }

    private ImageSource? preview;
    public ImageSource? Preview
    {
        get => preview;
        set
        {
            if (SetProperty(ref preview, value))
                OnPropertyChanged(nameof(HasPreview));
        }
    }

    public bool HasPreview => preview is not null;
}

/// <summary>Чат пары: текст, фото, реакции, закрепления, поиск, read receipts и SignalR.</summary>
public partial class ChatViewModel(
    DuetApi api, SessionStore session, RealtimeService realtime, MediaCacheService media) : ObservableObject
{
    private IReadOnlyList<MessageDto> _source = [];
    private bool _attached;
    private int _loading;
    private bool _reloadRequested;

    public ObservableCollection<ChatMessageItem> Messages { get; } = [];

    [ObservableProperty] private string draft = "";
    [ObservableProperty] private string searchQuery = "";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? status;

    public bool IsMine(MessageDto m) => m.SenderId == session.Me?.Id;

    public void Init()
    {
        if (_attached) return;
        _attached = true;
        realtime.ChatChanged += OnChatChanged;
        realtime.CycleOrQuotaChanged += OnQuotaChanged;
    }

    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        realtime.ChatChanged -= OnChatChanged;
        realtime.CycleOrQuotaChanged -= OnQuotaChanged;
    }

    private void OnChatChanged() => MainThread.BeginInvokeOnMainThread(() => _ = UiGuard.RunAsync(LoadAsync));
    private void OnQuotaChanged() => MainThread.BeginInvokeOnMainThread(() => _ = UiGuard.RunAsync(LoadQuotaAsync));

    /// <summary>Один полёт за раз: частые SignalR-тиклы не должны параллельно перерисовывать список.</summary>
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
                    var page = string.IsNullOrWhiteSpace(SearchQuery)
                        ? await api.ListMessagesAsync()
                        : await api.SearchMessagesAsync(SearchQuery.Trim());
                    _source = page?.Items ?? [];
                    Render();
                    if (_source.Count > 0)
                        try { await api.MarkReadAsync(_source[0].Id); } catch (Exception) { }
                }
                catch (ApiException ex) { Error = ex.Message; }
                catch (Exception) { Error = "Нет связи с сервером."; }
                finally { IsBusy = false; }
                if (!_reloadRequested) break;
            }
        }
        finally { Volatile.Write(ref _loading, 0); }
    }

    public async Task LoadQuotaAsync()
    {
        try
        {
            var q = await api.GetQuotaAsync();
            if (q is not null)
                Status = q.UploadBlocked ? "Хранилище заполнено (95%) — загрузка заблокирована"
                    : q.Warning ? "Хранилище заполнено на 80%+ — пора освободить место"
                    : null;
        }
        catch (Exception) { }
    }

    private void Render()
    {
        var me = session.Me?.Id;
        var items = _source.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
        {
        Messages.Clear();
        foreach (var m in items)
        {
            var body = m.DeletedAt is not null ? "Сообщение удалено"
                : m.Kind == MessageKind.Text ? m.Body
                : string.IsNullOrWhiteSpace(m.Body) ? null : $"📎 {m.Body}";
            var item = new ChatMessageItem(
                m,
                m.SenderId == me,
                body,
                m.CreatedAt.ToLocalTime().ToString("HH:mm"),
                m.AttachmentId is not null,
                m.IsPinned,
                m.Reactions?.Sum(r => r.UserIds.Count) > 0);
            Messages.Add(item);
            if (m.AttachmentId is { } attachmentId && m.DeletedAt is null)
            {
                if (media.TryGet(attachmentId, out var cached))
                    item.Preview = ImageSource.FromStream(() => new MemoryStream(cached));
                else
                    _ = LoadPreviewAsync(item, attachmentId);
            }
        }
        if (Messages.Count > 0)
            MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
            {
                if (Shell.Current?.CurrentPage is Pages.ChatPage page)
                    page.ScrollToLast();
            }));
        }));
    }

    [RelayCommand]
    private async Task SendAsync()
    {
        var text = Draft?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        Error = null;
        try
        {
            var sent = await api.SendMessageAsync(new MessageUpsertDto(
                Guid.NewGuid(), MessageKind.Text, text, null, null));
            if (sent is not null)
            {
                Draft = "";
                await LoadAsync();
                try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); }
                catch (Exception) { /* вибрация отключена или недоступна */ }
            }
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером — сообщение не отправлено."; }
    }

    [RelayCommand]
    private async Task AttachPhotoAsync()
    {
        try
        {
            var photos = await MediaPicker.Default.PickPhotosAsync();
            var photo = photos.FirstOrDefault();
            if (photo is null) return;
            IsBusy = true;
            Error = null;
            await using var stream = await photo.OpenReadAsync();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            var bytes = ms.ToArray();
            var mime = string.IsNullOrWhiteSpace(photo.ContentType) ? "image/jpeg" : photo.ContentType;
            var init = await api.InitUploadAsync(new UploadInitRequest(
                AttachmentKind.Image, mime, bytes.Length, photo.FileName));
            if (init is null) { Error = "Не удалось начать загрузку."; return; }
            var chunk = Math.Max(1, init.ChunkSize);
            for (var part = 0; part < init.TotalParts; part++)
            {
                var offset = part * chunk;
                var len = Math.Min(chunk, bytes.Length - offset);
                if (len <= 0) break;
                await api.PutUploadPartAsync(init.UploadId, part, bytes.AsSpan(offset, len).ToArray());
            }
            var attachment = await api.CompleteUploadAsync(init.UploadId);
            if (attachment is null) { Error = "Не удалось завершить загрузку."; return; }
            await api.SendMessageAsync(new MessageUpsertDto(
                Guid.NewGuid(), MessageKind.Image,
                string.IsNullOrWhiteSpace(Draft) ? null : Draft.Trim(), attachment.Id, null));
            Draft = "";
            await LoadAsync();
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception ex) { Error = ex.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery)) SearchQuery = "";
        await LoadAsync();
    }

    [RelayCommand]
    private async Task ReactAsync(MessageDto message)
    {
        try { await api.SetReactionAsync(message.Id, "♥"); await LoadAsync(); }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task TogglePinAsync(MessageDto message)
    {
        try { await api.SetPinAsync(message.Id, !message.IsPinned); await LoadAsync(); }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task EditAsync(MessageDto message)
    {
        if (!IsMine(message) || message.DeletedAt is not null || message.Kind != MessageKind.Text) return;
        if (Shell.Current is null) return;
        var text = await Shell.Current.DisplayPromptAsync("Редактировать", "Новый текст сообщения:",
            initialValue: message.Body, accept: "Сохранить", cancel: "Отмена");
        if (text is null) return;
        try { await api.EditMessageAsync(message.Id, new MessageEditDto(text, message.Version)); await LoadAsync(); }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task DeleteAsync(MessageDto message)
    {
        if (!IsMine(message) || message.DeletedAt is not null || Shell.Current is null) return;
        var yes = await Shell.Current.DisplayAlertAsync("Удалить для обоих?",
            "Сообщение исчезнет у вас и у партнёра.", "Удалить", "Отмена");
        if (!yes) return;
        try { await api.DeleteMessageAsync(message.Id); await LoadAsync(); }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private async Task OpenPhotoAsync(Guid attachmentId)
    {
        var bytes = await media.GetAsync(attachmentId);
        if (bytes is null || bytes.Length == 0)
        {
            Error = "Не удалось загрузить фото.";
            return;
        }
        if (Shell.Current is null) return;
        await Shell.Current.Navigation.PushModalAsync(new PhotoViewerPage(bytes));
    }

    private async Task LoadPreviewAsync(ChatMessageItem item, Guid attachmentId)
    {
        var bytes = await media.GetAsync(attachmentId);
        if (bytes is null || bytes.Length == 0) return;
        MainThread.BeginInvokeOnMainThread(() => UiGuard.Execute(() =>
        {
            if (Messages.Contains(item))
                item.Preview = ImageSource.FromStream(() => new MemoryStream(bytes));
        }));
    }
}
