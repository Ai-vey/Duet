namespace Duet.Server.Configuration;

/// <summary>Параметры аутентификации и инвайтов.</summary>
public sealed class DuetOptions
{
    public const string SectionName = "Duet";

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
    public int InviteTtlHours { get; set; } = 24;
    public int MaxFailedLogins { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    public long DefaultMediaQuotaBytes { get; set; } = 200L * 1024 * 1024 * 1024;
    public int SoftDeleteRetentionDays { get; set; } = 30;
    public int AuditRetentionDays { get; set; } = 90;
}
