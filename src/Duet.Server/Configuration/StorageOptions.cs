namespace Duet.Server.Configuration;

/// <summary>
/// Раскладка хранилища по ревизии 3: все пути на одном томе.
/// В разработке — SSD (тестовые данные), в проде — новый CMR HDD (не SMR).
/// Запись на E: (ST500LT012) запрещена; там допустимы только вторые копии бэкапов после rescue.
/// </summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Каталог оригиналов фото/видео/voice/circle/файлов.</summary>
    public string OriginalsPath { get; set; } = string.Empty;

    /// <summary>Каталог превью; горячие чтения кешируются в IMemoryCache.</summary>
    public string ThumbsPath { get; set; } = string.Empty;

    /// <summary>Временные части загрузки; тот же том, что Originals (атомарный File.Move).</summary>
    public string TempPath { get; set; } = string.Empty;

    /// <summary>Лимит кеша превью в RAM, МБ (рекомендуется 1024–2048).</summary>
    public int PreviewCacheMb { get; set; } = 1536;

    public int ChunkSizeBytes { get; set; } = 4 * 1024 * 1024;
    public long MaxPhotoBytes { get; set; } = 25L * 1024 * 1024;
    public long MaxVideoBytes { get; set; } = 500L * 1024 * 1024;
    public long MaxVoiceBytes { get; set; } = 10L * 1024 * 1024;
    public int MaxCircleSeconds { get; set; } = 60;

    /// <summary>JSON-отчёт infra/smart-check.ps1; до первой записи SMART обязан быть пройден.</summary>
    public string SmartStatusJsonPath { get; set; } = string.Empty;
    public bool RequireSmartCheck { get; set; } = true;

    /// <summary>Приёмник ночных бэкапов на другом физическом диске.</summary>
    public string BackupPath { get; set; } = string.Empty;

    /// <summary>Вторая копия бэкапов (post-rescue E:), с верификацией SHA-256. Автоудаления здесь нет.</summary>
    public string BackupSecondCopyPath { get; set; } = string.Empty;

    public int BackupRetentionDays { get; set; } = 30;
    public string PgDumpPath { get; set; } = "pg_dump";

    public const int QuotaWarningPercent = 80;
    public const int QuotaBlockPercent = 95;
}
