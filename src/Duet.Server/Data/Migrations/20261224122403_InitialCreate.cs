using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Duet.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "public");

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entity_type = table.Column<string>(type: "text", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "text", nullable: false),
                    metadata = table.Column<string>(type: "text", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "couples",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    media_quota_bytes = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_couples", x => x.id);
                    table.CheckConstraint("CK_couples_quota", "media_quota_bytes > 0");
                    table.CheckConstraint("CK_couples_status", "status IN ('Forming', 'Active')");
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.id);
                    table.CheckConstraint("CK_settings_scope", "scope IN ('user', 'couple')");
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    login = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    password_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    failed_login_count = table.Column<int>(type: "integer", nullable: false),
                    locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cycle_public_key = table.Column<byte[]>(type: "bytea", nullable: true),
                    cycle_key_version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("CK_users_role", "role IN ('Owner', 'Member')");
                });

            migrationBuilder.CreateTable(
                name: "change_log",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "text", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    op = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_change_log", x => x.id);
                    table.CheckConstraint("CK_change_log_op", "op IN ('upsert', 'delete')");
                    table.ForeignKey(
                        name: "fk_change_log_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "attachments",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploader_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    path = table.Column<string>(type: "text", nullable: false),
                    thumb_path = table.Column<string>(type: "text", nullable: true),
                    mime = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: true),
                    width = table.Column<int>(type: "integer", nullable: true),
                    height = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachments", x => x.id);
                    table.CheckConstraint("CK_attachments_kind", "kind IN ('Image', 'Video', 'File', 'Voice', 'Circle')");
                    table.CheckConstraint("CK_attachments_status", "status IN ('ready', 'orphan', 'deleting')");
                    table.ForeignKey(
                        name: "fk_attachments_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_attachments_users_uploader_id",
                        column: x => x.uploader_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "couple_members",
                schema: "public",
                columns: table => new
                {
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_couple_members", x => new { x.couple_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_couple_members_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_couple_members_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cycle_entries",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enc_payload = table.Column<byte[]>(type: "bytea", nullable: false),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cycle_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_cycle_entries_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cycle_profiles",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enc_payload = table.Column<byte[]>(type: "bytea", nullable: false),
                    salt = table.Column<byte[]>(type: "bytea", nullable: false),
                    wrapped_dek = table.Column<byte[]>(type: "bytea", nullable: false),
                    recovery_salt = table.Column<byte[]>(type: "bytea", nullable: true),
                    recovery_wrapped_dek = table.Column<byte[]>(type: "bytea", nullable: true),
                    key_version = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cycle_profiles", x => x.id);
                    table.ForeignKey(
                        name: "fk_cycle_profiles_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cycle_shared",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    level = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    enc_payload = table.Column<byte[]>(type: "bytea", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cycle_shared", x => x.id);
                    table.CheckConstraint("CK_cycle_shared_distinct", "owner_user_id <> partner_user_id");
                    table.CheckConstraint("CK_cycle_shared_level", "level IN ('None', 'Hints', 'Dates')");
                    table.CheckConstraint("CK_cycle_shared_payload", "level <> 'None' OR enc_payload IS NULL");
                    table.ForeignKey(
                        name: "fk_cycle_shared_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cycle_shared_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_cycle_shared_users_partner_user_id",
                        column: x => x.partner_user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "devices",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platform = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    fcm_token = table.Column<string>(type: "text", nullable: true),
                    app_version = table.Column<string>(type: "text", nullable: true),
                    push_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_devices", x => x.id);
                    table.ForeignKey(
                        name: "fk_devices_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "events",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_all_day = table.Column<bool>(type: "boolean", nullable: false),
                    location = table.Column<string>(type: "text", nullable: true),
                    rrule = table.Column<string>(type: "text", nullable: true),
                    recurrence_exdates = table.Column<DateTimeOffset[]>(type: "timestamp with time zone[]", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_events_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_events_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "invites",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    code_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invites", x => x.id);
                    table.ForeignKey(
                        name: "fk_invites_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_invites_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tasks",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    assignee_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    parent_task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    priority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_all_day = table.Column<bool>(type: "boolean", nullable: false),
                    rrule = table.Column<string>(type: "text", nullable: true),
                    recurrence_exdates = table.Column<DateTimeOffset[]>(type: "timestamp with time zone[]", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tasks", x => x.id);
                    table.CheckConstraint("CK_tasks_assignee_mode", "assignee_mode IN ('Self', 'Partner', 'Joint')");
                    table.CheckConstraint("CK_tasks_priority", "priority IN ('Low', 'Normal', 'High', 'Urgent')");
                    table.CheckConstraint("CK_tasks_status", "status IN ('Todo', 'InProgress', 'Done')");
                    table.ForeignKey(
                        name: "fk_tasks_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tasks_tasks_parent_task_id",
                        column: x => x.parent_task_id,
                        principalSchema: "public",
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tasks_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "upload_sessions",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploader_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    declared_mime = table.Column<string>(type: "text", nullable: false),
                    declared_size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    expected_sha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    chunk_size = table.Column<int>(type: "integer", nullable: false),
                    total_parts = table.Column<int>(type: "integer", nullable: false),
                    received_parts = table.Column<int[]>(type: "integer[]", nullable: false),
                    temp_path = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_upload_sessions", x => x.id);
                    table.CheckConstraint("CK_upload_sessions_status", "status IN ('init', 'uploading', 'processing', 'completed', 'aborted', 'expired')");
                    table.ForeignKey(
                        name: "fk_upload_sessions_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_upload_sessions_users_uploader_id",
                        column: x => x.uploader_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "messages",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    body = table.Column<string>(type: "text", nullable: true),
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reply_to_id = table.Column<Guid>(type: "uuid", nullable: true),
                    edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messages", x => x.id);
                    table.CheckConstraint("CK_messages_kind", "kind IN ('Text', 'Image', 'Video', 'File', 'Voice', 'Circle')");
                    table.ForeignKey(
                        name: "fk_messages_attachments_attachment_id",
                        column: x => x.attachment_id,
                        principalSchema: "public",
                        principalTable: "attachments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_messages_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_messages_messages_reply_to_id",
                        column: x => x.reply_to_id,
                        principalSchema: "public",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_messages_users_sender_id",
                        column: x => x.sender_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_ref_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    family_id = table.Column<Guid>(type: "uuid", nullable: false),
                    replaced_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_devices_device_ref_id",
                        column: x => x.device_ref_id,
                        principalSchema: "public",
                        principalTable: "devices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_refresh_tokens_refresh_tokens_replaced_by_id",
                        column: x => x.replaced_by_id,
                        principalSchema: "public",
                        principalTable: "refresh_tokens",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_refresh_tokens_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reminders",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offset_minutes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reminders", x => x.id);
                    table.CheckConstraint("CK_reminders_single_target", "num_nonnulls(task_id, event_id) = 1");
                    table.ForeignKey(
                        name: "fk_reminders_events_event_id",
                        column: x => x.event_id,
                        principalSchema: "public",
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reminders_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "public",
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reminders_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "task_assignees",
                schema: "public",
                columns: table => new
                {
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_assignees", x => new { x.task_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_task_assignees_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "public",
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_task_assignees_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chat_reads",
                schema: "public",
                columns: table => new
                {
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_read_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chat_reads", x => new { x.couple_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_chat_reads_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_chat_reads_messages_last_read_message_id",
                        column: x => x.last_read_message_id,
                        principalSchema: "public",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_chat_reads_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pinned_messages",
                schema: "public",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pinned_messages", x => new { x.message_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_pinned_messages_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "public",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_pinned_messages_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reactions",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    emoji = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reactions", x => x.id);
                    table.ForeignKey(
                        name: "fk_reactions_messages_message_id",
                        column: x => x.message_id,
                        principalSchema: "public",
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_reactions_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_couple_id_status",
                schema: "public",
                table: "attachments",
                columns: new[] { "couple_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_created_at",
                schema: "public",
                table: "attachments",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_sha256",
                schema: "public",
                table: "attachments",
                column: "sha256");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_uploader_id",
                schema: "public",
                table: "attachments",
                column: "uploader_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_couple_id_occurred_at",
                schema: "public",
                table: "audit_log",
                columns: new[] { "couple_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entity_type_entity_id",
                schema: "public",
                table: "audit_log",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_occurred_at",
                schema: "public",
                table: "audit_log",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_change_log_couple_id_id",
                schema: "public",
                table: "change_log",
                columns: new[] { "couple_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_change_log_occurred_at",
                schema: "public",
                table: "change_log",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_chat_reads_last_read_message_id",
                schema: "public",
                table: "chat_reads",
                column: "last_read_message_id");

            migrationBuilder.CreateIndex(
                name: "ix_chat_reads_user_id",
                schema: "public",
                table: "chat_reads",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_couple_members_joined_at",
                schema: "public",
                table: "couple_members",
                column: "joined_at");

            migrationBuilder.CreateIndex(
                name: "ix_couple_members_user_id",
                schema: "public",
                table: "couple_members",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_couples_created_at",
                schema: "public",
                table: "couples",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_entries_created_at",
                schema: "public",
                table: "cycle_entries",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_entries_user_id_client_guid",
                schema: "public",
                table: "cycle_entries",
                columns: new[] { "user_id", "client_guid" },
                unique: true,
                filter: "client_guid IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_entries_user_id_deleted_at_updated_at",
                schema: "public",
                table: "cycle_entries",
                columns: new[] { "user_id", "deleted_at", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_cycle_profiles_updated_at",
                schema: "public",
                table: "cycle_profiles",
                column: "updated_at");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_profiles_user_id",
                schema: "public",
                table: "cycle_profiles",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_shared_couple_id_owner_user_id",
                schema: "public",
                table: "cycle_shared",
                columns: new[] { "couple_id", "owner_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cycle_shared_created_at",
                schema: "public",
                table: "cycle_shared",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_shared_owner_user_id",
                schema: "public",
                table: "cycle_shared",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_cycle_shared_partner_user_id",
                schema: "public",
                table: "cycle_shared",
                column: "partner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_devices_created_at",
                schema: "public",
                table: "devices",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_devices_fcm_token",
                schema: "public",
                table: "devices",
                column: "fcm_token",
                filter: "fcm_token IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_devices_user_id_device_id",
                schema: "public",
                table: "devices",
                columns: new[] { "user_id", "device_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_events_couple_id_client_guid",
                schema: "public",
                table: "events",
                columns: new[] { "couple_id", "client_guid" },
                unique: true,
                filter: "client_guid IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_events_couple_id_deleted_at_updated_at",
                schema: "public",
                table: "events",
                columns: new[] { "couple_id", "deleted_at", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_events_couple_id_start_at",
                schema: "public",
                table: "events",
                columns: new[] { "couple_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_events_created_at",
                schema: "public",
                table: "events",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_events_created_by",
                schema: "public",
                table: "events",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_invites_code_hash",
                schema: "public",
                table: "invites",
                column: "code_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invites_couple_id_created_at",
                schema: "public",
                table: "invites",
                columns: new[] { "couple_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invites_created_by",
                schema: "public",
                table: "invites",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_invites_expires_at",
                schema: "public",
                table: "invites",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_messages_attachment_id",
                schema: "public",
                table: "messages",
                column: "attachment_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_couple_id_client_guid",
                schema: "public",
                table: "messages",
                columns: new[] { "couple_id", "client_guid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_messages_couple_id_created_at_id",
                schema: "public",
                table: "messages",
                columns: new[] { "couple_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_couple_id_deleted_at",
                schema: "public",
                table: "messages",
                columns: new[] { "couple_id", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_reply_to_id",
                schema: "public",
                table: "messages",
                column: "reply_to_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_sender_id",
                schema: "public",
                table: "messages",
                column: "sender_id");

            migrationBuilder.CreateIndex(
                name: "ix_pinned_messages_user_id_created_at",
                schema: "public",
                table: "pinned_messages",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reactions_created_at",
                schema: "public",
                table: "reactions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_reactions_message_id_user_id_emoji",
                schema: "public",
                table: "reactions",
                columns: new[] { "message_id", "user_id", "emoji" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reactions_user_id",
                schema: "public",
                table: "reactions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_created_at",
                schema: "public",
                table: "refresh_tokens",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_device_ref_id",
                schema: "public",
                table: "refresh_tokens",
                column: "device_ref_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_expires_at",
                schema: "public",
                table: "refresh_tokens",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_family_id",
                schema: "public",
                table: "refresh_tokens",
                column: "family_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_replaced_by_id",
                schema: "public",
                table: "refresh_tokens",
                column: "replaced_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_token_hash",
                schema: "public",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_refresh_tokens_user_id_device_ref_id",
                schema: "public",
                table: "refresh_tokens",
                columns: new[] { "user_id", "device_ref_id" });

            migrationBuilder.CreateIndex(
                name: "ix_reminders_created_at",
                schema: "public",
                table: "reminders",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_reminders_event_id",
                schema: "public",
                table: "reminders",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_reminders_task_id_event_id",
                schema: "public",
                table: "reminders",
                columns: new[] { "task_id", "event_id" });

            migrationBuilder.CreateIndex(
                name: "ix_reminders_user_id",
                schema: "public",
                table: "reminders",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_settings_scope_owner_id_key",
                schema: "public",
                table: "settings",
                columns: new[] { "scope", "owner_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_task_assignees_user_id",
                schema: "public",
                table: "task_assignees",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_couple_id_client_guid",
                schema: "public",
                table: "tasks",
                columns: new[] { "couple_id", "client_guid" },
                unique: true,
                filter: "client_guid IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_couple_id_deleted_at_updated_at",
                schema: "public",
                table: "tasks",
                columns: new[] { "couple_id", "deleted_at", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_couple_id_due_at",
                schema: "public",
                table: "tasks",
                columns: new[] { "couple_id", "due_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_couple_id_parent_task_id",
                schema: "public",
                table: "tasks",
                columns: new[] { "couple_id", "parent_task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_created_at",
                schema: "public",
                table: "tasks",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_created_by",
                schema: "public",
                table: "tasks",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_parent_task_id",
                schema: "public",
                table: "tasks",
                column: "parent_task_id");

            migrationBuilder.CreateIndex(
                name: "ix_upload_sessions_couple_id_status",
                schema: "public",
                table: "upload_sessions",
                columns: new[] { "couple_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_upload_sessions_created_at",
                schema: "public",
                table: "upload_sessions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_upload_sessions_expires_at",
                schema: "public",
                table: "upload_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_upload_sessions_uploader_id",
                schema: "public",
                table: "upload_sessions",
                column: "uploader_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_created_at",
                schema: "public",
                table: "users",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_users_login",
                schema: "public",
                table: "users",
                column: "login",
                unique: true);
            // Индекс полнотекстового поиска и доменные инварианты, не выразимые средствами EF Core.
            migrationBuilder.Sql("""
                CREATE INDEX ix_messages_body_fts ON messages USING GIN (to_tsvector('simple', coalesce(body, '')));

                CREATE OR REPLACE FUNCTION duet_enforce_couple_member_limit() RETURNS trigger AS $$
                DECLARE
                    v_count integer;
                    v_status text;
                BEGIN
                    SELECT status INTO v_status FROM couples WHERE id = NEW.couple_id;
                    SELECT count(*) INTO v_count FROM couple_members WHERE couple_id = NEW.couple_id;
                    IF v_status = 'Active' OR v_count >= 2 THEN
                        RAISE EXCEPTION 'couple_full: пара может содержать не более двух участников' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_couple_members_max2
                    BEFORE INSERT OR UPDATE OF couple_id ON couple_members
                    FOR EACH ROW EXECUTE FUNCTION duet_enforce_couple_member_limit();

                CREATE OR REPLACE FUNCTION duet_enforce_couple_active() RETURNS trigger AS $$
                DECLARE
                    v_count integer;
                BEGIN
                    IF NEW.status = 'Active' THEN
                        SELECT count(*) INTO v_count FROM couple_members WHERE couple_id = NEW.id;
                        IF v_count <> 2 THEN
                            RAISE EXCEPTION 'couple_inactive: active пара требует ровно два участника' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_couples_active_two_members
                    BEFORE UPDATE OF status ON couples
                    FOR EACH ROW EXECUTE FUNCTION duet_enforce_couple_active();

                CREATE OR REPLACE FUNCTION duet_enforce_task_completion() RETURNS trigger AS $$
                DECLARE
                    v_total integer;
                    v_done integer;
                BEGIN
                    IF NEW.status = 'Done' THEN
                        SELECT count(*), count(*) FILTER (WHERE completed_at IS NOT NULL)
                          INTO v_total, v_done FROM task_assignees WHERE task_id = NEW.id;
                        IF v_total = 0 OR v_done <> v_total THEN
                            RAISE EXCEPTION 'joint_incomplete: задача закрывается только когда все исполнители отметили выполнение' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_tasks_all_assignees_completed
                    BEFORE INSERT OR UPDATE OF status ON tasks
                    FOR EACH ROW EXECUTE FUNCTION duet_enforce_task_completion();

                CREATE OR REPLACE FUNCTION duet_enforce_assignee_of_done_task() RETURNS trigger AS $$
                DECLARE
                    v_status text;
                BEGIN
                    SELECT status INTO v_status FROM tasks WHERE id = NEW.task_id;
                    IF v_status = 'Done' AND NEW.completed_at IS NULL THEN
                        RAISE EXCEPTION 'joint_incomplete: нельзя добавить невыполненного исполнителя в закрытую задачу' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_task_assignees_done_guard
                    BEFORE INSERT OR UPDATE OF completed_at ON task_assignees
                    FOR EACH ROW EXECUTE FUNCTION duet_enforce_assignee_of_done_task();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_task_assignees_done_guard ON task_assignees;
                DROP TRIGGER IF EXISTS trg_tasks_all_assignees_completed ON tasks;
                DROP TRIGGER IF EXISTS trg_couples_active_two_members ON couples;
                DROP TRIGGER IF EXISTS trg_couple_members_max2 ON couple_members;
                DROP FUNCTION IF EXISTS duet_enforce_assignee_of_done_task();
                DROP FUNCTION IF EXISTS duet_enforce_task_completion();
                DROP FUNCTION IF EXISTS duet_enforce_couple_active();
                DROP FUNCTION IF EXISTS duet_enforce_couple_member_limit();
                DROP INDEX IF EXISTS ix_messages_body_fts;
                """);

            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "public");

            migrationBuilder.DropTable(
                name: "change_log",
                schema: "public");

            migrationBuilder.DropTable(
                name: "chat_reads",
                schema: "public");

            migrationBuilder.DropTable(
                name: "couple_members",
                schema: "public");

            migrationBuilder.DropTable(
                name: "cycle_entries",
                schema: "public");

            migrationBuilder.DropTable(
                name: "cycle_profiles",
                schema: "public");

            migrationBuilder.DropTable(
                name: "cycle_shared",
                schema: "public");

            migrationBuilder.DropTable(
                name: "invites",
                schema: "public");

            migrationBuilder.DropTable(
                name: "pinned_messages",
                schema: "public");

            migrationBuilder.DropTable(
                name: "reactions",
                schema: "public");

            migrationBuilder.DropTable(
                name: "refresh_tokens",
                schema: "public");

            migrationBuilder.DropTable(
                name: "reminders",
                schema: "public");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "public");

            migrationBuilder.DropTable(
                name: "task_assignees",
                schema: "public");

            migrationBuilder.DropTable(
                name: "upload_sessions",
                schema: "public");

            migrationBuilder.DropTable(
                name: "messages",
                schema: "public");

            migrationBuilder.DropTable(
                name: "devices",
                schema: "public");

            migrationBuilder.DropTable(
                name: "events",
                schema: "public");

            migrationBuilder.DropTable(
                name: "tasks",
                schema: "public");

            migrationBuilder.DropTable(
                name: "attachments",
                schema: "public");

            migrationBuilder.DropTable(
                name: "couples",
                schema: "public");

            migrationBuilder.DropTable(
                name: "users",
                schema: "public");
        }
    }
}
