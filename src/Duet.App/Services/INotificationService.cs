namespace Duet.App.Services;

/// <summary>Локальные уведомления о действиях партнёра (data-only, без содержимого).</summary>
public interface INotificationService
{
    /// <summary>Создать канал и запросить разрешение на Android 13+.</summary>
    Task InitializeAsync();

    /// <summary>Показать уведомление по типу события (message / event / hug).</summary>
    Task ShowPartnerAsync(string kind);
}

/// <summary>Платформенная заглушка для не-Android сборок.</summary>
public sealed class NoOpNotificationService : INotificationService
{
    public Task InitializeAsync() => Task.CompletedTask;
    public Task ShowPartnerAsync(string kind) => Task.CompletedTask;
}
