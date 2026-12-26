using Duet.Server.Data.Entities;
using Duet.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Data;

/// <summary>Контекст PostgreSQL модульного монолита Duet. Все временные метки — UTC.</summary>
public sealed class DuetDbContext(DbContextOptions<DuetDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Couple> Couples => Set<Couple>();
    public DbSet<CoupleMember> CoupleMembers => Set<CoupleMember>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignee> TaskAssignees => Set<TaskAssignee>();
    public DbSet<EventItem> Events => Set<EventItem>();
    public DbSet<Reminder> Reminders => Set<Reminder>();

    public DbSet<Message> Messages => Set<Message>();
    public DbSet<ChatRead> ChatReads => Set<ChatRead>();
    public DbSet<Reaction> Reactions => Set<Reaction>();
    public DbSet<PinnedMessage> PinnedMessages => Set<PinnedMessage>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<UploadSession> UploadSessions => Set<UploadSession>();

    public DbSet<CycleProfile> CycleProfiles => Set<CycleProfile>();
    public DbSet<CycleEntry> CycleEntries => Set<CycleEntry>();
    public DbSet<CycleShare> CycleShares => Set<CycleShare>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ChangeLogRecord> ChangeLog => Set<ChangeLogRecord>();

    public DbSet<SharedList> SharedLists => Set<SharedList>();
    public DbSet<SharedListItem> SharedListItems => Set<SharedListItem>();
    public DbSet<Hug> Hugs => Set<Hug>();
    public DbSet<WeeklyDigest> WeeklyDigests => Set<WeeklyDigest>();
    public DbSet<YearCapsule> YearCapsules => Set<YearCapsule>();
    public DbSet<Expense> Expenses => Set<Expense>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("public");

        ConfigureIdentity(modelBuilder);
        ConfigurePlanner(modelBuilder);
        ConfigureChatAndMedia(modelBuilder);
        ConfigureCycle(modelBuilder);
        ConfigureSystem(modelBuilder);
        ConfigureCoupleFeatures(modelBuilder);
        ConfigureBudget(modelBuilder);
    }

    private static void ConfigureIdentity(ModelBuilder mb)
    {
        mb.Entity<User>(e =>
        {
            e.ToTable("users", t =>
            {
                t.HasCheckConstraint("CK_users_role", "role IN ('Owner', 'Member')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Login).HasMaxLength(64).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.PasswordHash).IsRequired();
            e.HasIndex(x => x.Login).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<Couple>(e =>
        {
            e.ToTable("couples", t =>
            {
                t.HasCheckConstraint("CK_couples_status", "status IN ('Forming', 'Active')");
                t.HasCheckConstraint("CK_couples_quota", "media_quota_bytes > 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<CoupleMember>(e =>
        {
            e.ToTable("couple_members");
            e.HasKey(x => new { x.CoupleId, x.UserId });
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.JoinedAt);
        });

        mb.Entity<Invite>(e =>
        {
            e.ToTable("invites");
            e.HasKey(x => x.Id);
            e.Property(x => x.CodeHash).IsRequired().HasMaxLength(32);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CodeHash).IsUnique();
            e.HasIndex(x => new { x.CoupleId, x.CreatedAt });
            e.HasIndex(x => x.ExpiresAt);
        });

        mb.Entity<Device>(e =>
        {
            e.ToTable("devices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Platform).HasMaxLength(32);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.DeviceId }).IsUnique();
            e.HasIndex(x => x.FcmToken).HasFilter("fcm_token IS NOT NULL");
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).IsRequired().HasMaxLength(32);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceRefId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<RefreshToken>().WithMany().HasForeignKey(x => x.ReplacedById).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.DeviceRefId });
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.ExpiresAt);
            e.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigurePlanner(ModelBuilder mb)
    {
        mb.Entity<TaskItem>(e =>
        {
            e.ToTable("tasks", t =>
            {
                t.HasCheckConstraint("CK_tasks_assignee_mode", "assignee_mode IN ('Self', 'Partner', 'Joint')");
                t.HasCheckConstraint("CK_tasks_status", "status IN ('Todo', 'InProgress', 'Done')");
                t.HasCheckConstraint("CK_tasks_priority", "priority IN ('Low', 'Normal', 'High', 'Urgent')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(512).IsRequired();
            e.Property(x => x.AssigneeMode).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(16);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.ParentTaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CoupleId, x.DueAt });
            e.HasIndex(x => new { x.CoupleId, x.DeletedAt, x.UpdatedAt });
            e.HasIndex(x => new { x.CoupleId, x.ClientGuid }).IsUnique().HasFilter("client_guid IS NOT NULL");
            e.HasIndex(x => new { x.CoupleId, x.ParentTaskId });
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<TaskAssignee>(e =>
        {
            e.ToTable("task_assignees");
            e.HasKey(x => new { x.TaskId, x.UserId });
            e.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.UserId);
        });

        mb.Entity<EventItem>(e =>
        {
            e.ToTable("events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(512).IsRequired();
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.StartAt });
            e.HasIndex(x => new { x.CoupleId, x.DeletedAt, x.UpdatedAt });
            e.HasIndex(x => new { x.CoupleId, x.ClientGuid }).IsUnique().HasFilter("client_guid IS NOT NULL");
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<Reminder>(e =>
        {
            e.ToTable("reminders", t =>
            {
                t.HasCheckConstraint("CK_reminders_single_target", "num_nonnulls(task_id, event_id) = 1");
            });
            e.HasKey(x => x.Id);
            e.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<EventItem>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TaskId, x.EventId });
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigureChatAndMedia(ModelBuilder mb)
    {
        mb.Entity<Message>(e =>
        {
            e.ToTable("messages", t =>
            {
                t.HasCheckConstraint("CK_messages_kind", "kind IN ('Text', 'Image', 'Video', 'File', 'Voice', 'Circle')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Attachment>().WithMany().HasForeignKey(x => x.AttachmentId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.ReplyToId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.CoupleId, x.ClientGuid }).IsUnique();
            e.HasIndex(x => new { x.CoupleId, x.CreatedAt, x.Id });
            e.HasIndex(x => new { x.CoupleId, x.DeletedAt });
        });

        mb.Entity<ChatRead>(e =>
        {
            e.ToTable("chat_reads");
            e.HasKey(x => new { x.CoupleId, x.UserId });
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.LastReadMessageId).OnDelete(DeleteBehavior.SetNull);
        });

        mb.Entity<Reaction>(e =>
        {
            e.ToTable("reactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Emoji).HasMaxLength(32).IsRequired();
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.MessageId, x.UserId, x.Emoji }).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<PinnedMessage>(e =>
        {
            e.ToTable("pinned_messages");
            e.HasKey(x => new { x.MessageId, x.UserId });
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        mb.Entity<Attachment>(e =>
        {
            e.ToTable("attachments", t =>
            {
                t.HasCheckConstraint("CK_attachments_kind", "kind IN ('Image', 'Video', 'File', 'Voice', 'Circle')");
                t.HasCheckConstraint("CK_attachments_status", "status IN ('ready', 'orphan', 'deleting')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Path).IsRequired();
            e.Property(x => x.Mime).HasMaxLength(128).IsRequired();
            e.Property(x => x.Sha256).IsRequired().HasMaxLength(32);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UploaderId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.Status });
            e.HasIndex(x => x.Sha256);
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<UploadSession>(e =>
        {
            e.ToTable("upload_sessions", t =>
            {
                t.HasCheckConstraint("CK_upload_sessions_status", "status IN ('init', 'uploading', 'processing', 'completed', 'aborted', 'expired')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.TempPath).IsRequired();
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UploaderId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.Status });
            e.HasIndex(x => x.ExpiresAt);
            e.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigureCycle(ModelBuilder mb)
    {
        mb.Entity<CycleProfile>(e =>
        {
            e.ToTable("cycle_profiles");
            e.HasKey(x => x.Id);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.UpdatedAt);
        });

        mb.Entity<CycleEntry>(e =>
        {
            e.ToTable("cycle_entries");
            e.HasKey(x => x.Id);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.ClientGuid }).IsUnique().HasFilter("client_guid IS NOT NULL");
            e.HasIndex(x => new { x.UserId, x.DeletedAt, x.UpdatedAt });
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<CycleShare>(e =>
        {
            e.ToTable("cycle_shared", t =>
            {
                t.HasCheckConstraint("CK_cycle_shared_level", "level IN ('None', 'Hints', 'Dates')");
                t.HasCheckConstraint("CK_cycle_shared_distinct", "owner_user_id <> partner_user_id");
                t.HasCheckConstraint("CK_cycle_shared_payload", "level <> 'None' OR enc_payload IS NULL");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(16);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.PartnerUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CoupleId, x.OwnerUserId }).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigureSystem(ModelBuilder mb)
    {
        mb.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_log");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OccurredAt);
            e.HasIndex(x => new { x.CoupleId, x.OccurredAt });
            e.HasIndex(x => new { x.EntityType, x.EntityId });
        });

        mb.Entity<Setting>(e =>
        {
            e.ToTable("settings", t =>
            {
                t.HasCheckConstraint("CK_settings_scope", "scope IN ('user', 'couple')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Scope).HasMaxLength(16);
            e.Property(x => x.Key).HasMaxLength(128).IsRequired();
            e.HasIndex(x => new { x.Scope, x.OwnerId, x.Key }).IsUnique();
        });

        mb.Entity<ChangeLogRecord>(e =>
        {
            e.ToTable("change_log", t =>
            {
                t.HasCheckConstraint("CK_change_log_op", "op IN ('upsert', 'delete')");
            });
            e.HasKey(x => x.Id);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CoupleId, x.Id });
            e.HasIndex(x => x.OccurredAt);
        });
    }

    private static void ConfigureCoupleFeatures(ModelBuilder mb)
    {
        mb.Entity<SharedList>(e =>
        {
            e.ToTable("shared_lists", t =>
            {
                t.HasCheckConstraint("CK_shared_lists_emoji_len", "char_length(emoji) <= 16");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(128).IsRequired();
            e.Property(x => x.Emoji).HasMaxLength(16).IsRequired();
            e.Property(x => x.Color).HasMaxLength(24).IsRequired();
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.DeletedAt, x.UpdatedAt });
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<SharedListItem>(e =>
        {
            e.ToTable("shared_list_items");
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).HasMaxLength(512).IsRequired();
            e.HasOne<SharedList>().WithMany().HasForeignKey(x => x.ListId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CheckedBy).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.ListId, x.ClientGuid }).IsUnique();
            e.HasIndex(x => new { x.ListId, x.Position });
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<Hug>(e =>
        {
            e.ToTable("hugs", t =>
            {
                t.HasCheckConstraint("CK_hugs_note_len", "note IS NULL OR char_length(note) <= 240");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Note).HasMaxLength(240);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CoupleId, x.ClientGuid }).IsUnique();
            e.HasIndex(x => new { x.CoupleId, x.CreatedAt });
        });

        mb.Entity<WeeklyDigest>(e =>
        {
            e.ToTable("weekly_digests");
            e.HasKey(x => x.Id);
            e.Property(x => x.Highlight).HasMaxLength(240);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CoupleId, x.WeekStart }).IsUnique();
            e.HasIndex(x => x.CreatedAt);
        });

        mb.Entity<YearCapsule>(e =>
        {
            e.ToTable("year_capsules", t =>
            {
                t.HasCheckConstraint("CK_year_capsules_year", "year BETWEEN 2000 AND 2100");
                t.HasCheckConstraint("CK_year_capsules_sha256", "char_length(sha256) = 64");
            });
            e.HasKey(x => x.Id);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.Year });
            e.HasIndex(x => x.CreatedAt);
        });
    }

    private static void ConfigureBudget(ModelBuilder mb)
    {
        mb.Entity<Expense>(e =>
        {
            e.ToTable("expenses", t =>
            {
                t.HasCheckConstraint("CK_expenses_amount", "amount > 0 AND amount <= 1000000000");
                t.HasCheckConstraint("CK_expenses_category_len", "category IS NULL OR char_length(category) <= 64");
                t.HasCheckConstraint("CK_expenses_note_len", "note IS NULL OR char_length(note) <= 500");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasPrecision(14, 2).IsRequired();
            e.Property(x => x.Category).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<Couple>().WithMany().HasForeignKey(x => x.CoupleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.CoupleId, x.ClientGuid }).IsUnique();
            e.HasIndex(x => new { x.CoupleId, x.DeletedAt, x.SpentOn });
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
