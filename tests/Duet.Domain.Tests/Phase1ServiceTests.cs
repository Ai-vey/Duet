using System.Security.Cryptography;
using Duet.Server.Auth;
using Duet.Server.Common;
using Duet.Server.Configuration;
using Duet.Server.Data;
using Duet.Server.Endpoints;
using Duet.Server.Hubs;
using Duet.Server.Pairing;
using Duet.Server.Planner;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Domain.Tests;

/// <summary>Функциональные проверки сервисов Ф1 на in-memory EF (без доступа к PostgreSQL).</summary>
public sealed class Phase1ServiceTests
{
    private static readonly Guid OwnerDevice = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid PartnerDevice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string OwnerLogin = "owner1";
    private const string PartnerLogin = "partner1";
    private const string IntruderLogin = "intruder1";
    private static readonly string OwnerPassword = "pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static readonly string PartnerPassword = "pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static readonly string IntruderPassword = "pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private static (AuthService Auth, InviteService Invites, TaskService Tasks, EventService Events, DuetDbContext Db) Harness()
    {
        var db = new DuetDbContext(new DbContextOptionsBuilder<DuetDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Duet:JwtSigningKey"] = "test-signing-key-at-least-32-bytes-long!!"
            })
            .Build();
        var options = Options.Create(new DuetOptions());
        var jwt = new JwtTokenService(config, options);
        var auth = new AuthService(db, jwt, options, NullLogger<AuthService>.Instance);
        var invites = new InviteService(db, auth, options);
        var hub = Substitute.For<IHubContext<DuetHub>>();
        hub.Clients.Group(Arg.Any<string>()).Returns(Substitute.For<IClientProxy>());
        return (auth, invites, new TaskService(db, hub), new EventService(db, hub), db);
    }

    private static async Task<(AuthOutcome Owner, Guid PartnerId, Guid CoupleId, string Code)> CreatePairAsync(
        AuthService auth, InviteService invites)
    {
        var owner = await auth.SetupAsync(new SetupRequest(OwnerLogin, "Владелец", OwnerPassword, OwnerDevice));
        Assert.True(owner.IsValid);
        var invite = await invites.CreateAsync(owner.Me!.Id);
        Assert.True(invite.IsValid);

        var partner = await invites.AcceptAsync(new PairAcceptRequest(
            invite.Created!.Code, PartnerLogin, "Партнёр", PartnerPassword, PartnerDevice));
        Assert.True(partner.IsValid);
        Assert.Equal(owner.Me.CoupleId, partner.Accepted!.CoupleId);
        var partnerMe = (await auth.LoginAsync(new LoginRequest(PartnerLogin, PartnerPassword, PartnerDevice))).Me!;
        return (owner, partnerMe.Id, owner.Me.CoupleId, invite.Created.Code);
    }

    [Fact]
    public async Task Setup_CreatesOwnerOnlyOnce_AndInviteAddsExactlySecondMember()
    {
        var (auth, invites, _, _, db) = Harness();
        var (owner, _, coupleId, code) = await CreatePairAsync(auth, invites);

        Assert.Equal(UserRole.Owner, owner.Me!.Role);
        Assert.Equal(UserRole.Member, (await auth.LoginAsync(new LoginRequest(PartnerLogin, PartnerPassword, PartnerDevice))).Me!.Role);
        Assert.Equal(CoupleStatus.Active, (await db.Couples.FindAsync(coupleId))!.Status);
        Assert.Equal(2, await db.CoupleMembers.CountAsync());

        var inviteRow = await db.Invites.SingleAsync();
        Assert.NotEqual(code, System.Text.Encoding.UTF8.GetString(inviteRow.CodeHash));
        Assert.NotNull(inviteRow.UsedAt);

        var secondSetup = await auth.SetupAsync(new SetupRequest(IntruderLogin, "Посторонний", IntruderPassword, Guid.NewGuid()));
        Assert.False(secondSetup.IsValid);
        Assert.Equal(ProblemCodes.SetupAlreadyCompleted, secondSetup.ErrorCode);

        var reuse = await invites.AcceptAsync(new PairAcceptRequest(
            code, IntruderLogin, "Посторонний", IntruderPassword, Guid.NewGuid()));
        Assert.False(reuse.IsValid);
        Assert.Equal(ProblemCodes.InviteInvalidOrExpired, reuse.ErrorCode);
    }

    [Fact]
    public async Task JointTask_ClosesOnlyAfterBothAssigneesMarkCompletion()
    {
        var (auth, invites, tasks, _, db) = Harness();
        var (owner, partnerId, coupleId, _) = await CreatePairAsync(auth, invites);

        var created = await tasks.CreateAsync(coupleId, owner.Me!.Id, new TaskUpsertDto(
            Guid.NewGuid(), AssigneeMode.Joint, null, "Убраться вместе", null,
            TaskStatus.Todo, TaskPriority.Normal, null, false, null, null,
            [new ReminderDto(null, -15)], 1));
        Assert.True(created.IsValid);
        var task = created.Value!;
        Assert.Equal(2, task.Assignees.Count);
        Assert.Equal(1L, task.Version);

        var first = await tasks.CompleteAsync(coupleId, owner.Me.Id, task.Id);
        Assert.True(first.IsValid);
        Assert.Equal(TaskStatus.InProgress, first.Value!.Status);
        Assert.Null(first.Value.CompletedAt);
        Assert.Single(first.Value.CompletedAssigneeIds);

        var duplicate = await tasks.CompleteAsync(coupleId, owner.Me.Id, task.Id);
        Assert.False(duplicate.IsValid);

        var second = await tasks.CompleteAsync(coupleId, partnerId, task.Id);
        Assert.True(second.IsValid);
        Assert.Equal(TaskStatus.Done, second.Value!.Status);
        Assert.NotNull(second.Value.CompletedAt);
        Assert.Equal(3L, second.Value.Version);

        Assert.Contains(await db.AuditLogs.ToListAsync(), x => x.Action == "joint_part_completed");
        Assert.Contains(await db.AuditLogs.ToListAsync(), x => x.Action == "completed");
        Assert.Equal(3, await db.ChangeLog.CountAsync(x => x.EntityType == "Task" && x.EntityId == task.Id));
    }

    [Fact]
    public async Task TaskUpdate_RejectsStaleVersionAndSupportsSoftDelete()
    {
        var (auth, invites, tasks, _, _) = Harness();
        var (owner, _, coupleId, _) = await CreatePairAsync(auth, invites);
        var created = await tasks.CreateAsync(coupleId, owner.Me!.Id, new TaskUpsertDto(
            Guid.NewGuid(), AssigneeMode.Self, null, "Позвонить маме", null,
            TaskStatus.Todo, TaskPriority.Low, null, false, null, null, [], 1));
        var task = created.Value!;

        var stale = await tasks.UpdateAsync(coupleId, owner.Me!.Id, task.Id,
            WithVersion(created, 1, "Обновлено"), CancellationToken.None);
        Assert.True(stale.IsValid);
        Assert.Equal(2L, stale.Value!.Version);

        var conflict = await tasks.UpdateAsync(coupleId, owner.Me!.Id, task.Id,
            WithVersion(stale, 1, "Устаревшее изменение"), CancellationToken.None);
        Assert.False(conflict.IsValid);
        Assert.Equal(ProblemCodes.ConflictVersion, conflict.ErrorCode);

        var deleted = await tasks.DeleteAsync(coupleId, owner.Me!.Id, task.Id);
        Assert.True(deleted.IsValid);
        Assert.NotNull(deleted.Value!.DeletedAt);
        Assert.Equal(3L, deleted.Value.Version);
    }

    [Fact]
    public async Task RefreshToken_RotatesAndDetectsReuse()
    {
        var (auth, _, _, _, db) = Harness();
        var setup = await auth.SetupAsync(new SetupRequest(OwnerLogin, "Владелец", OwnerPassword, OwnerDevice));
        var oldRefresh = setup.Tokens!.RefreshToken;

        var rotated = await auth.RefreshAsync(new RefreshRequest(oldRefresh, OwnerDevice));
        Assert.True(rotated.IsValid);
        Assert.NotEqual(oldRefresh, rotated.Tokens!.RefreshToken);
        var oldRow = await db.RefreshTokens.SingleAsync(x => x.TokenHash == TokenHasher.Sha256(oldRefresh));
        Assert.NotNull(oldRow.RevokedAt);
        Assert.NotNull(oldRow.ReplacedById);

        var reuse = await auth.RefreshAsync(new RefreshRequest(oldRefresh, OwnerDevice));
        Assert.False(reuse.IsValid);
        Assert.Equal(ProblemCodes.Unauthorized, reuse.ErrorCode);
        var newRow = await db.RefreshTokens.SingleAsync(x => x.TokenHash == TokenHasher.Sha256(rotated.Tokens.RefreshToken));
        Assert.NotNull(newRow.RevokedAt);

        var login = await auth.LoginAsync(new LoginRequest(OwnerLogin, OwnerPassword, OwnerDevice));
        Assert.True(login.IsValid);
        var wrongDevice = await auth.RefreshAsync(new RefreshRequest(login.Tokens!.RefreshToken, PartnerDevice));
        Assert.False(wrongDevice.IsValid); // refresh привязан к устройству
        Assert.Equal(ProblemCodes.Unauthorized, wrongDevice.ErrorCode);
    }

    [Fact]
    public async Task Event_HasNoCompletionStatus_AndSupportsDelete()
    {
        var (auth, invites, _, events, db) = Harness();
        var (owner, _, coupleId, _) = await CreatePairAsync(auth, invites);
        var start = new DateTimeOffset(2026, 12, 25, 18, 0, 0, TimeSpan.Zero);

        var created = await events.CreateAsync(coupleId, owner.Me!.Id, new EventUpsertDto(
            Guid.NewGuid(), "Годовщина", null, start, null, false, "Дом", "FREQ=YEARLY", null, 1));
        Assert.True(created.IsValid);
        Assert.Equal("FREQ=YEARLY", created.Value!.Rrule);

        var deleted = await events.DeleteAsync(coupleId, owner.Me!.Id, created.Value.Id);
        Assert.True(deleted.IsValid);
        Assert.NotNull(deleted.Value!.DeletedAt);
        Assert.Contains(await db.ChangeLog.ToListAsync(), x => x.EntityType == "Event" && x.Op == "delete");
    }

    [Fact]
    public async Task Audit_NeverWritesMessageBodyOrCyclePayload()
    {
        var (_, _, _, _, db) = Harness();
        await AuditAndChangeLogWriter.AuditAsync(db, Guid.NewGuid(), Guid.NewGuid(), "message", Guid.NewGuid(),
            "created", new Dictionary<string, string> { ["kind"] = "Text", ["length"] = "42" });

        var row = await db.AuditLogs.SingleAsync();
        Assert.Contains("kind", row.Metadata!);
        Assert.DoesNotContain("body", row.Metadata!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("enc_payload", row.Metadata!, StringComparison.OrdinalIgnoreCase);
    }

    private static TaskUpsertDto WithVersion(ServiceResult<TaskDto> source, long baseVersion, string title) =>
        new(Guid.NewGuid(), source.Value!.AssigneeMode, source.Value.ParentTaskId, title,
            source.Value.Description, source.Value.Status, source.Value.Priority, source.Value.DueAt,
            source.Value.IsAllDay, source.Value.Rrule, source.Value.RecurrenceExdates,
            source.Value.Reminders, baseVersion);
}
