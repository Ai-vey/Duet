using Duet.Server.Configuration;
using Duet.Server.PairFeatures;
using Duet.Server.Data;
using Duet.Server.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Duet.Server.Jobs;

/// <summary>Периодические задачи Quartz: ночная очистка и бэкап по расписанию из settings.</summary>
public static class DuetJobs
{
    public static async Task NightlyCleanupAsync(
        MediaService media,
        DuetDbContext db,
        IOptions<DuetOptions> options,
        ILoggerFactory logs,
        CancellationToken ct)
    {
        var log = logs.CreateLogger("Duet.Server.Jobs.Cleanup");
        try
        {
            var mediaRemoved = await media.CleanupAsync(ct);
            var now = DateTimeOffset.UtcNow;
            var auditCutoff = now.AddDays(-options.Value.AuditRetentionDays);
            var audits = await db.AuditLogs.Where(x => x.OccurredAt < auditCutoff).ExecuteDeleteAsync(ct);
            var tokens = await db.RefreshTokens
                .Where(x => x.ExpiresAt < now.AddDays(-7)).ExecuteDeleteAsync(ct);
            var invites = await db.Invites
                .Where(x => x.ExpiresAt < now.AddDays(-7)).ExecuteDeleteAsync(ct);
            log.LogInformation("Очистка: медиа={Media}, аудит={Audit}, токены={Tokens}, инвайты={Invites}",
                mediaRemoved, audits, tokens, invites);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Ошибка ночной очистки.");
        }
    }

    public static async Task HourlyBackupAsync(
        BackupService backups,
        ILoggerFactory logs,
        CancellationToken ct)
    {
        var log = logs.CreateLogger("Duet.Server.Jobs.Backup");
        try
        {
            var (enabled, hourUtc) = await backups.GetScheduleAsync(ct);
            if (!enabled || DateTimeOffset.UtcNow.Hour != hourUtc) return;
            var file = await backups.RunAsync(ct);
            if (file is null) log.LogWarning("Бэкап по расписанию не создан.");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Ошибка бэкапа по расписанию.");
        }
    }

    /// <summary>Еженедельный дайджест: понедельник 09:00 UTC, только счётчики без контента.</summary>
    public static async Task WeeklyDigestAsync(
        CoupleFeaturesService features,
        DuetDbContext db,
        ILoggerFactory logs,
        CancellationToken ct)
    {
        var log = logs.CreateLogger("Duet.Server.Jobs.Digest");
        try
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var monday = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
            var start = new DateTimeOffset(monday.Year, monday.Month, monday.Day, 0, 0, 0, TimeSpan.Zero);
            var coupleIds = await db.Couples.Select(x => x.Id).ToListAsync(ct);
            foreach (var coupleId in coupleIds)
                await features.GenerateDigestAsync(coupleId, start, ct);
            log.LogInformation("Недельный дайджест сформирован для пар: {Count}", coupleIds.Count);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Ошибка формирования недельного дайджеста.");
        }
    }
}
