using Duet.Server.Admin;
using Duet.Server.Chat;
using Duet.Server.Configuration;
using Duet.Server.Cycle;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Hubs;
using Duet.Server.Storage;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Duet.Domain.Tests;

/// <summary>Функциональные проверки Ф3/Ф4 (чат, цикл, медиа/квота, SMART, админка) на in-memory EF.</summary>
public sealed class Phase3ServiceTests
{
    private sealed record Harness(
        DuetDbContext Db, ChatService Chat, CycleService Cycle, MediaService Media,
        AdminService Admin, SmartService Smart, StorageOptions Storage, Guid CoupleId, Guid OwnerId, Guid PartnerId);

    private static Harness Build(bool requireSmart = false, string? smartJson = null, long quota = 1000)
    {
        var dir = Path.Combine(Path.GetTempPath(), "duet-tests", Guid.NewGuid().ToString("N"));
        var storage = new StorageOptions
        {
            OriginalsPath = Path.Combine(dir, "originals"),
            ThumbsPath = Path.Combine(dir, "thumbs"),
            TempPath = Path.Combine(dir, "temp"),
            BackupPath = Path.Combine(dir, "backups"),
            SmartStatusJsonPath = smartJson ?? Path.Combine(dir, "smart.json"),
            RequireSmartCheck = requireSmart,
            ChunkSizeBytes = 64 * 1024
        };

        var db = new DuetDbContext(new DbContextOptionsBuilder<DuetDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Duet:JwtSigningKey"] = "test-signing-key-at-least-32-bytes-long!!"
            }).Build();
        var duetOptions = Options.Create(new DuetOptions { DefaultMediaQuotaBytes = quota });
        var storageOptions = Options.Create(storage);
        var hub = Substitute.For<IHubContext<DuetHub>>();
        hub.Clients.Group(Arg.Any<string>()).Returns(Substitute.For<IClientProxy>());
        var smart = new SmartService(storageOptions, NullLogger<SmartService>.Instance);
        var push = new FcmPushSender(config, Substitute.For<IHttpClientFactory>(),
            NullLogger<FcmPushSender>.Instance, db);
        var media = new MediaService(db, storageOptions, duetOptions, smart, hub, push, NullLogger<MediaService>.Instance);
        var backups = new BackupService(config, storageOptions, db, NullLogger<BackupService>.Instance);
        var admin = new AdminService(db, smart, backups, push, duetOptions);

        var coupleId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var partnerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        db.Couples.Add(new Couple
        {
            Id = coupleId, Status = CoupleStatus.Active, MediaQuotaBytes = quota,
            CreatedAt = now, UpdatedAt = now
        });
        db.Users.AddRange(
            new User { Id = ownerId, Login = "owner1", DisplayName = "Владелец", Role = UserRole.Owner, CreatedAt = now, UpdatedAt = now },
            new User { Id = partnerId, Login = "partner1", DisplayName = "Партнёр", Role = UserRole.Member, CreatedAt = now, UpdatedAt = now });
        db.CoupleMembers.AddRange(
            new CoupleMember { CoupleId = coupleId, UserId = ownerId, JoinedAt = now },
            new CoupleMember { CoupleId = coupleId, UserId = partnerId, JoinedAt = now });
        db.SaveChanges();

        return new Harness(db, new ChatService(db, hub), new CycleService(db, hub),
            media, admin, smart, storage, coupleId, ownerId, partnerId);
    }

    [Fact]
    public async Task Chat_SendIsIdempotent_AndAuditNeverContainsMessageBody()
    {
        var h = Build();
        var secret = "secret-" + Guid.NewGuid().ToString("N");
        var request = new MessageUpsertDto(Guid.NewGuid(), MessageKind.Text, secret, null, null);

        var first = await h.Chat.SendAsync(h.CoupleId, h.OwnerId, request);
        var second = await h.Chat.SendAsync(h.CoupleId, h.OwnerId, request);

        Assert.True(first.IsValid);
        Assert.True(second.IsValid);
        Assert.Equal(first.Value!.Id, second.Value!.Id);
        Assert.Single(h.Db.Messages);
        var audit = await h.Db.AuditLogs.ToListAsync();
        Assert.NotEmpty(audit);
        Assert.All(audit, a => Assert.DoesNotContain(secret, a.Metadata ?? ""));
    }

    [Fact]
    public async Task Chat_EditOnlyByAuthor_WithVersionCheck_AndDeleteClearsBody()
    {
        var h = Build();
        var sent = await h.Chat.SendAsync(h.CoupleId, h.OwnerId,
            new MessageUpsertDto(Guid.NewGuid(), MessageKind.Text, "привет", null, null));
        var id = sent.Value!.Id;

        var foreign = await h.Chat.EditAsync(h.CoupleId, h.PartnerId, id, new MessageEditDto("чужое", 1));
        Assert.False(foreign.IsValid);
        Assert.Equal(ProblemCodes.Forbidden, foreign.ErrorCode);

        var conflict = await h.Chat.EditAsync(h.CoupleId, h.OwnerId, id, new MessageEditDto("конфликт", 99));
        Assert.False(conflict.IsValid);
        Assert.Equal(ProblemCodes.ConflictVersion, conflict.ErrorCode);

        var edited = await h.Chat.EditAsync(h.CoupleId, h.OwnerId, id, new MessageEditDto("обновлено", 1));
        Assert.True(edited.IsValid);
        Assert.Equal(2, edited.Value!.Version);

        var deleted = await h.Chat.DeleteAsync(h.CoupleId, h.OwnerId, id);
        Assert.True(deleted.IsValid);
        Assert.Null((await h.Db.Messages.FindAsync(id))!.Body);
    }

    [Fact]
    public async Task Chat_ReactionsToggle_AndPinsArePerUser()
    {
        var h = Build();
        var msg = (await h.Chat.SendAsync(h.CoupleId, h.OwnerId,
            new MessageUpsertDto(Guid.NewGuid(), MessageKind.Text, "кофе?", null, null))).Value!;

        var r1 = await h.Chat.SetReactionAsync(h.CoupleId, h.PartnerId, msg.Id, "♥");
        Assert.Single(r1.Value!);
        var r2 = await h.Chat.SetReactionAsync(h.CoupleId, h.PartnerId, msg.Id, "♥");
        Assert.Empty(r2.Value!);

        Assert.True(await h.Chat.SetPinAsync(h.CoupleId, h.OwnerId, new PinDto(msg.Id, true)));
        Assert.True(await h.Chat.SetPinAsync(h.CoupleId, h.PartnerId, new PinDto(msg.Id, false)));
        Assert.Single(await h.Db.PinnedMessages.ToListAsync());
    }

    [Fact]
    public async Task Cycle_ProfileVersionConflict_AndEntriesNeverEnterCoupleChangeLog()
    {
        var h = Build();
        Assert.False((await h.Cycle.GetProfileAsync(h.OwnerId)).IsValid);

        var profile = new CycleProfileUpsertDto(
            [1, 2, 3, 4], [5, 6, 7, 8], [9, 10], [11, 12], [13, 14], 1, 0);
        Assert.True((await h.Cycle.UpsertProfileAsync(h.OwnerId, profile)).IsValid);
        Assert.Equal(ProblemCodes.ConflictVersion,
            (await h.Cycle.UpsertProfileAsync(h.OwnerId, profile with { BaseVersion = 5 })).ErrorCode);

        var entryGuid = Guid.NewGuid();
        var entry = await h.Cycle.UpsertEntryAsync(h.OwnerId,
            new CycleEntryUpsertDto(entryGuid, [42, 43, 44]));
        Assert.True(entry.IsValid);
        Assert.Equal(ProblemCodes.ConflictVersion,
            (await h.Cycle.UpsertEntryAsync(h.OwnerId,
                new CycleEntryUpsertDto(entryGuid, [42, 43, 44], 99))).ErrorCode);

        var changes = await h.Db.ChangeLog.Where(x => x.CoupleId == h.CoupleId).ToListAsync();
        Assert.Empty(changes);
        Assert.Single(await h.Db.CycleEntries.ToListAsync());
        Assert.True((await h.Cycle.DeleteEntryAsync(h.OwnerId, entry.Value!.Id)).IsValid);
        Assert.Empty((await h.Cycle.ListEntriesAsync(h.OwnerId, null, 10)).Items);
    }

    [Fact]
    public async Task Cycle_ShareRequiresOwner_PairedCouple_AndExplicitPayload()
    {
        var h = Build();
        var share = new CycleShareUpsertDto(CycleShareLevel.Hints, [1, 2, 3], 0);

        Assert.Equal(ProblemCodes.Forbidden,
            (await h.Cycle.UpsertShareAsync(h.CoupleId, h.PartnerId, share)).ErrorCode);
        Assert.Equal(ProblemCodes.ValidationFailed,
            (await h.Cycle.UpsertShareAsync(h.CoupleId, h.OwnerId, share with { EncPayload = null })).ErrorCode);
        Assert.Equal(ProblemCodes.ValidationFailed,
            (await h.Cycle.UpsertShareAsync(h.CoupleId, h.OwnerId,
                new CycleShareUpsertDto(CycleShareLevel.None, [1], 0))).ErrorCode);

        var ok = await h.Cycle.UpsertShareAsync(h.CoupleId, h.OwnerId, share);
        Assert.True(ok.IsValid);
        Assert.Equal(CycleShareLevel.Hints, ok.Value!.Level);
        Assert.Equal(ProblemCodes.ConflictVersion,
            (await h.Cycle.UpsertShareAsync(h.CoupleId, h.OwnerId, share)).ErrorCode);
        Assert.True((await h.Cycle.GetShareAsync(h.CoupleId, h.PartnerId)).Value!.EncPayload!.Length > 0);
    }

    [Fact]
    public async Task Media_QuotaWarnAt80_AndBlockAt95()
    {
        var h = Build(quota: 1000);
        h.Db.Attachments.Add(new Attachment
        {
            Id = Guid.NewGuid(), CoupleId = h.CoupleId, UploaderId = h.OwnerId,
            Kind = AttachmentKind.Image, Path = "a.jpg", Mime = "image/jpeg",
            SizeBytes = 810, Sha256 = new byte[32], CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await h.Db.SaveChangesAsync();
        var q1 = await h.Media.GetQuotaAsync(h.CoupleId);
        Assert.True(q1.Warning);
        Assert.False(q1.UploadBlocked);

        h.Db.Attachments.Add(new Attachment
        {
            Id = Guid.NewGuid(), CoupleId = h.CoupleId, UploaderId = h.OwnerId,
            Kind = AttachmentKind.Image, Path = "b.jpg", Mime = "image/jpeg",
            SizeBytes = 150, Sha256 = new byte[32], CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await h.Db.SaveChangesAsync();
        var q2 = await h.Media.GetQuotaAsync(h.CoupleId);
        Assert.True(q2.Warning);
        Assert.True(q2.UploadBlocked);

        var init = await h.Media.InitUploadAsync(h.CoupleId, h.OwnerId,
            new UploadInitRequest(AttachmentKind.Image, "image/jpeg", 128, null));
        Assert.False(init.IsValid);
        Assert.Equal(ProblemCodes.QuotaBlocked, init.ErrorCode);
    }

    [Fact]
    public async Task Smart_AllowsWriteOnlyWithoutAlerts_WhenGateEnabled()
    {
        var path = Path.Combine(Path.GetTempPath(), "duet-smart-test", Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            {"Model":"CMR-HDD","Serial":"S1","Attributes":{"05":0,"C5":0,"C6":0,"09":10,"C1":20}}
            """);
        var ok = Build(requireSmart: true, smartJson: path);
        Assert.False(ok.Smart.ReadStatus()!.Alert);
        Assert.True(ok.Smart.IsWriteAllowed());

        File.WriteAllText(path, """
            {"Model":"CMR-HDD","Serial":"S1","Attributes":{"05":2,"C5":0,"C6":0,"09":10,"C1":20}}
            """);
        Assert.True(ok.Smart.ReadStatus()!.Alert);
        Assert.False(ok.Smart.IsWriteAllowed());

        var missing = Build(requireSmart: true);
        Assert.False(missing.Smart.IsWriteAllowed());
        var blocked = await missing.Media.InitUploadAsync(missing.CoupleId, missing.OwnerId,
            new UploadInitRequest(AttachmentKind.Image, "image/jpeg", 128, null));
        Assert.Equal(ProblemCodes.SmartCheckRequired, blocked.ErrorCode);
    }

    [Fact]
    public async Task Admin_DashboardIsMetadataOnly_AndQuotaUpdateWritesSetting()
    {
        var h = Build();
        await h.Chat.SendAsync(h.CoupleId, h.OwnerId,
            new MessageUpsertDto(Guid.NewGuid(), MessageKind.Text, "приватный текст", null, null));
        var dashboard = await h.Admin.DashboardAsync();
        Assert.Equal(1, dashboard.Counts["messages"]);
        Assert.True(dashboard.Counts.ContainsKey("users"));
        var json = System.Text.Json.JsonSerializer.Serialize(dashboard);
        Assert.DoesNotContain("приватный текст", json);

        var logs = await h.Admin.LogsAsync(0, 100);
        Assert.All(logs, l => Assert.DoesNotContain("приватный текст", l.Message));

        Assert.True(await h.Admin.UpdateQuotaAsync(h.CoupleId,
            new AdminQuotaUpdateDto(2048), h.OwnerId));
        Assert.Equal(2048, (await h.Db.Couples.FindAsync(h.CoupleId))!.MediaQuotaBytes);
        Assert.Single(await h.Db.Settings.Where(x => x.Key == "media_quota_bytes").ToListAsync());
    }

    [Fact]
    public async Task Admin_SessionRevoke_LeavesOnlyActiveSessions()
    {
        var h = Build();
        var device = new Device { Id = Guid.NewGuid(), UserId = h.PartnerId, DeviceId = Guid.NewGuid(), LastSeenAt = DateTimeOffset.UtcNow };
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(), UserId = h.PartnerId, DeviceRefId = device.Id,
            TokenHash = new byte[32], FamilyId = Guid.NewGuid(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30), CreatedAt = DateTimeOffset.UtcNow
        };
        h.Db.Devices.Add(device);
        h.Db.RefreshTokens.Add(token);
        await h.Db.SaveChangesAsync();

        Assert.True(await h.Admin.RevokeSessionAsync(token.Id, h.OwnerId));
        Assert.False(await h.Admin.RevokeSessionAsync(token.Id, h.OwnerId));
        Assert.NotNull((await h.Db.RefreshTokens.FindAsync(token.Id))!.RevokedAt);
        Assert.Empty(await h.Admin.SessionsAsync());
    }
}
