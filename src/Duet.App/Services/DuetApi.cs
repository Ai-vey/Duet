using Duet.Shared.Contracts;

namespace Duet.App.Services;

/// <summary>Типизированные вызовы API Duet (контракты Duet.Shared).</summary>
public sealed class DuetApi(ApiClient http)
{
    public ApiClient Client => http;

    // Auth
    public Task<TokenPair?> SetupAsync(SetupRequest request, CancellationToken ct = default) =>
        http.PostAsync<TokenPair>(ApiRoutes.Auth.Setup, request, ct);

    public Task<TokenPair?> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        http.PostAsync<TokenPair>(ApiRoutes.Auth.Login, request, ct);

    public Task<MeDto?> MeAsync(CancellationToken ct = default) =>
        http.GetAsync<MeDto>(ApiRoutes.Auth.Me, ct);

    public Task LogoutAsync(string refreshToken, CancellationToken ct = default) =>
        http.PostAsync(ApiRoutes.Auth.Logout, new LogoutRequest(refreshToken), ct);

    // Pairing
    public Task<PairPreviewDto?> PreviewAsync(string code, CancellationToken ct = default) =>
        http.GetAsync<PairPreviewDto>($"{ApiRoutes.Pairing.Preview}?code={Uri.EscapeDataString(code)}", ct);

    public Task<PairAcceptResult?> AcceptAsync(PairAcceptRequest request, CancellationToken ct = default) =>
        http.PostAsync<PairAcceptResult>(ApiRoutes.Pairing.Accept, request, ct);

    public Task<InviteCreatedDto?> CreateInviteAsync(CancellationToken ct = default) =>
        http.PostAsync<InviteCreatedDto>(ApiRoutes.Pairing.Invites, null, ct);

    // Tasks
    public Task<PagedResult<TaskDto>?> ListTasksAsync(string? cursor = null, CancellationToken ct = default) =>
        http.GetAsync<PagedResult<TaskDto>>(TasksQuery(cursor), ct);

    public Task<TaskDto?> CreateTaskAsync(TaskUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<TaskDto>(ApiRoutes.Tasks.Root, dto, ct);

    public Task<TaskDto?> UpdateTaskAsync(Guid id, TaskUpsertDto dto, CancellationToken ct = default) =>
        http.PatchAsync<TaskDto>($"{ApiRoutes.Tasks.Root}/{id}", dto, ct);

    public Task<TaskDto?> CompleteTaskAsync(Guid id, CancellationToken ct = default) =>
        http.PostAsync<TaskDto>($"{ApiRoutes.Tasks.Root}/{id}/complete", null, ct);

    public Task<TaskDto?> ReopenTaskAsync(Guid id, CancellationToken ct = default) =>
        http.PostAsync<TaskDto>($"{ApiRoutes.Tasks.Root}/{id}/reopen", null, ct);

    public Task DeleteTaskAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync($"{ApiRoutes.Tasks.Root}/{id}", ct);

    // Events
    public Task<PagedResult<EventDto>?> ListEventsAsync(string? cursor = null, CancellationToken ct = default) =>
        http.GetAsync<PagedResult<EventDto>>(EventsQuery(cursor), ct);

    public Task<EventDto?> CreateEventAsync(EventUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<EventDto>(ApiRoutes.Events.Root, dto, ct);

    public Task<EventDto?> UpdateEventAsync(Guid id, EventUpsertDto dto, CancellationToken ct = default) =>
        http.PatchAsync<EventDto>($"{ApiRoutes.Events.Root}/{id}", dto, ct);

    public Task DeleteEventAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync($"{ApiRoutes.Events.Root}/{id}", ct);

    // Chat
    public Task<PagedResult<MessageDto>?> ListMessagesAsync(string? cursor = null, CancellationToken ct = default) =>
        http.GetAsync<PagedResult<MessageDto>>(
            ApiRoutes.Chat.Messages + "?limit=100" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"), ct);

    public Task<PagedResult<MessageDto>?> SearchMessagesAsync(string q, CancellationToken ct = default) =>
        http.GetAsync<PagedResult<MessageDto>>(
            $"{ApiRoutes.Chat.Search}?q={Uri.EscapeDataString(q)}&limit=50", ct);

    public Task<MessageDto?> SendMessageAsync(MessageUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<MessageDto>(ApiRoutes.Chat.Messages, dto, ct);

    public Task<MessageDto?> EditMessageAsync(Guid id, MessageEditDto dto, CancellationToken ct = default) =>
        http.PatchAsync<MessageDto>($"{ApiRoutes.Chat.Messages}/{id}", dto, ct);

    public Task<MessageDto?> DeleteMessageAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync<MessageDto>($"{ApiRoutes.Chat.Messages}/{id}", ct);

    public Task<MessageDto?> SetReactionAsync(Guid id, string emoji, CancellationToken ct = default) =>
        http.PutAsync<MessageDto>($"{ApiRoutes.Chat.Messages}/{id}/reactions", new ReactionUpsertDto(emoji), ct);

    public Task SetPinAsync(Guid id, bool pinned, CancellationToken ct = default) =>
        http.PostAsync($"{ApiRoutes.Chat.Messages}/{id}/pin", new PinDto(id, pinned), ct);

    public Task<ReadReceiptDto?> MarkReadAsync(Guid? lastReadMessageId, CancellationToken ct = default) =>
        http.PostAsync<ReadReceiptDto>(ApiRoutes.Chat.Read, new ChatReadRequest(lastReadMessageId), ct);

    // Media
    public Task<UploadInitResult?> InitUploadAsync(UploadInitRequest request, CancellationToken ct = default) =>
        http.PostAsync<UploadInitResult>(ApiRoutes.Media.Uploads, request, ct);

    public Task<UploadStatusDto?> PutUploadPartAsync(Guid uploadId, int part, byte[] bytes, CancellationToken ct = default) =>
        http.SendBytesAsync<UploadStatusDto>(HttpMethod.Put,
            $"{ApiRoutes.Media.Uploads}/{uploadId}/parts/{part}", bytes, "application/octet-stream", ct);

    public Task<AttachmentDto?> CompleteUploadAsync(Guid uploadId, CancellationToken ct = default) =>
        http.PostAsync<AttachmentDto>($"{ApiRoutes.Media.Uploads}/{uploadId}/complete", null, ct);

    public Task<QuotaStatusDto?> GetQuotaAsync(CancellationToken ct = default) =>
        http.GetAsync<QuotaStatusDto>(ApiRoutes.Media.Quota, ct);

    public Task<byte[]> GetMediaContentAsync(Guid id, CancellationToken ct = default) =>
        http.GetBytesAsync($"{ApiRoutes.Media.Content.Replace("{id:guid}", id.ToString())}", ct);

    // Cycle (E2E — сервер видит только bytea)
    public Task<CycleProfileDto?> GetCycleProfileAsync(CancellationToken ct = default) =>
        http.GetAsync<CycleProfileDto>(ApiRoutes.Cycle.Profile, ct);

    public Task<CycleProfileDto?> UpsertCycleProfileAsync(CycleProfileUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<CycleProfileDto>(ApiRoutes.Cycle.Profile, dto, ct);

    public Task<PagedResult<CycleEntryDto>?> ListCycleEntriesAsync(string? cursor = null, CancellationToken ct = default) =>
        http.GetAsync<PagedResult<CycleEntryDto>>(
            ApiRoutes.Cycle.Entries + "?limit=100" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"), ct);

    public Task<CycleEntryDto?> CreateCycleEntryAsync(CycleEntryUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<CycleEntryDto>(ApiRoutes.Cycle.Entries, dto, ct);

    public Task<CycleEntryDto?> DeleteCycleEntryAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync<CycleEntryDto>($"{ApiRoutes.Cycle.Entries}/{id}", ct);

    public Task<CycleShareDto?> GetCycleShareAsync(CancellationToken ct = default) =>
        http.GetAsync<CycleShareDto>(ApiRoutes.Cycle.Share, ct);

    public Task<CycleShareDto?> UpsertCycleShareAsync(CycleShareUpsertDto dto, CancellationToken ct = default) =>
        http.PutAsync<CycleShareDto>(ApiRoutes.Cycle.Share, dto, ct);

    // Парные фичи (Ф7)
    public Task<IReadOnlyList<SharedListDto>?> ListSharedListsAsync(CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<SharedListDto>>(ApiRoutes.Lists.Root, ct);

    public Task<IReadOnlyList<SharedListItemDto>?> ListSharedListItemsAsync(Guid listId, CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<SharedListItemDto>>($"{ApiRoutes.Lists.Root}/{listId}/items", ct);

    public Task<SharedListDto?> CreateSharedListAsync(SharedListUpsertDto dto, CancellationToken ct = default) =>
        http.PostAsync<SharedListDto>(ApiRoutes.Lists.Root, dto, ct);

    public Task<SharedListDto?> UpdateSharedListAsync(Guid id, SharedListUpsertDto dto, CancellationToken ct = default) =>
        http.PatchAsync<SharedListDto>($"{ApiRoutes.Lists.Root}/{id}", dto, ct);

    public Task<SharedListDto?> DeleteSharedListAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync<SharedListDto>($"{ApiRoutes.Lists.Root}/{id}", ct);

    public Task<SharedListItemDto?> AddSharedListItemAsync(Guid listId, SharedListItemCreateDto dto, CancellationToken ct = default) =>
        http.PostAsync<SharedListItemDto>($"{ApiRoutes.Lists.Root}/{listId}/items", dto, ct);

    public Task<SharedListItemDto?> UpdateSharedListItemAsync(Guid listId, Guid itemId, SharedListItemUpdateDto dto, CancellationToken ct = default) =>
        http.PatchAsync<SharedListItemDto>($"{ApiRoutes.Lists.Root}/{listId}/items/{itemId}", dto, ct);

    public Task<SharedListItemDto?> DeleteSharedListItemAsync(Guid listId, Guid itemId, CancellationToken ct = default) =>
        http.DeleteAsync<SharedListItemDto>($"{ApiRoutes.Lists.Root}/{listId}/items/{itemId}", ct);

    public Task<IReadOnlyList<AnniversaryCountdownDto>?> GetCountdownAsync(CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<AnniversaryCountdownDto>>(ApiRoutes.Anniversaries.Countdown, ct);

    public Task<HugDto?> SendHugAsync(HugCreateDto dto, CancellationToken ct = default) =>
        http.PostAsync<HugDto>(ApiRoutes.Hugs.Root, dto, ct);

    public Task<HugStatsDto?> GetHugStatsAsync(CancellationToken ct = default) =>
        http.GetAsync<HugStatsDto>(ApiRoutes.Hugs.Stats, ct);

    public Task<IReadOnlyList<StreakDto>?> GetStreaksAsync(CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<StreakDto>>(ApiRoutes.Streaks.Root, ct);

    public Task<WeeklyDigestDto?> GetCurrentDigestAsync(CancellationToken ct = default) =>
        http.GetAsync<WeeklyDigestDto>(ApiRoutes.Digest.Current, ct);

    public Task<IReadOnlyList<WeeklyDigestDto>?> GetDigestHistoryAsync(CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<WeeklyDigestDto>>(ApiRoutes.Digest.History, ct);

    public Task<IReadOnlyList<YearCapsuleSummaryDto>?> ListCapsulesAsync(CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<YearCapsuleSummaryDto>>(ApiRoutes.Capsules.Root, ct);

    public Task<YearCapsuleDto?> CreateCapsuleAsync(YearCapsuleCreateDto dto, CancellationToken ct = default) =>
        http.PostAsync<YearCapsuleDto>(ApiRoutes.Capsules.Root, dto, ct);

    public Task<YearCapsuleDto?> GetCapsuleAsync(Guid id, CancellationToken ct = default) =>
        http.GetAsync<YearCapsuleDto>($"{ApiRoutes.Capsules.Root}/{id}", ct);

    public Task<YearCapsuleSummaryDto?> PurgeHotAsync(Guid id, bool confirm, CancellationToken ct = default) =>
        http.PostAsync<YearCapsuleSummaryDto>($"{ApiRoutes.Capsules.Root}/{id}/purge-hot", new CapsulePurgeRequestDto(confirm), ct);

    // Бюджет: журнал трат в рублях
    public Task<IReadOnlyList<ExpenseDto>?> ListExpensesAsync(int? year, int? month, CancellationToken ct = default) =>
        http.GetAsync<IReadOnlyList<ExpenseDto>>(BudgetQuery(ApiRoutes.Budget.Root, year, month), ct);

    public Task<ExpenseSummaryDto?> GetExpenseSummaryAsync(int year, int month, CancellationToken ct = default) =>
        http.GetAsync<ExpenseSummaryDto>(BudgetQuery(ApiRoutes.Budget.Summary, year, month), ct);

    public Task<ExpenseDto?> CreateExpenseAsync(ExpenseCreateDto dto, CancellationToken ct = default) =>
        http.PostAsync<ExpenseDto>(ApiRoutes.Budget.Root, dto, ct);

    public Task<ExpenseDto?> DeleteExpenseAsync(Guid id, CancellationToken ct = default) =>
        http.DeleteAsync<ExpenseDto>($"{ApiRoutes.Budget.Root}/{id}", ct);

    // Sync
    public Task<SyncEnvelope?> SyncAsync(string? since, CancellationToken ct = default) =>
        http.GetAsync<SyncEnvelope>(
            ApiRoutes.Sync.Delta + (string.IsNullOrEmpty(since) ? "?limit=200" : $"?limit=200&since={Uri.EscapeDataString(since)}"), ct);

    private static string TasksQuery(string? cursor) =>
        ApiRoutes.Tasks.Root + "?limit=200" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}");

    private static string EventsQuery(string? cursor) =>
        ApiRoutes.Events.Root + "?limit=200" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}");

    private static string BudgetQuery(string route, int? year, int? month)
    {
        var parts = new List<string>();
        if (year is { } y) parts.Add($"year={y}");
        if (month is { } m) parts.Add($"month={m}");
        return parts.Count == 0 ? route : $"{route}?{string.Join('&', parts)}";
    }
}
