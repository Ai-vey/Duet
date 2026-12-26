using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Duet.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class CoupleFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hugs",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hugs", x => x.id);
                    table.CheckConstraint("CK_hugs_note_len", "note IS NULL OR char_length(note) <= 240");
                    table.ForeignKey(
                        name: "fk_hugs_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_hugs_users_sender_id",
                        column: x => x.sender_id,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "shared_lists",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    emoji = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    color = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shared_lists", x => x.id);
                    table.CheckConstraint("CK_shared_lists_emoji_len", "char_length(emoji) <= 16");
                    table.ForeignKey(
                        name: "fk_shared_lists_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_shared_lists_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "weekly_digests",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    week_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    message_count = table.Column<int>(type: "integer", nullable: false),
                    task_completed_count = table.Column<int>(type: "integer", nullable: false),
                    hug_count = table.Column<int>(type: "integer", nullable: false),
                    active_days = table.Column<int>(type: "integer", nullable: false),
                    highlight = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weekly_digests", x => x.id);
                    table.ForeignKey(
                        name: "fk_weekly_digests_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "year_capsules",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    encrypted_archive = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hot_purged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_year_capsules", x => x.id);
                    table.CheckConstraint("CK_year_capsules_sha256", "char_length(sha256) = 64");
                    table.CheckConstraint("CK_year_capsules_year", "year BETWEEN 2000 AND 2100");
                    table.ForeignKey(
                        name: "fk_year_capsules_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_year_capsules_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "shared_list_items",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    @checked = table.Column<bool>(name: "checked", type: "boolean", nullable: false),
                    checked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    position = table.Column<int>(type: "integer", nullable: false),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shared_list_items", x => x.id);
                    table.ForeignKey(
                        name: "fk_shared_list_items_shared_lists_list_id",
                        column: x => x.list_id,
                        principalSchema: "public",
                        principalTable: "shared_lists",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_shared_list_items_users_checked_by",
                        column: x => x.checked_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_hugs_couple_id_client_guid",
                schema: "public",
                table: "hugs",
                columns: new[] { "couple_id", "client_guid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_hugs_couple_id_created_at",
                schema: "public",
                table: "hugs",
                columns: new[] { "couple_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_hugs_sender_id",
                schema: "public",
                table: "hugs",
                column: "sender_id");

            migrationBuilder.CreateIndex(
                name: "ix_shared_list_items_checked_by",
                schema: "public",
                table: "shared_list_items",
                column: "checked_by");

            migrationBuilder.CreateIndex(
                name: "ix_shared_list_items_created_at",
                schema: "public",
                table: "shared_list_items",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_shared_list_items_list_id_client_guid",
                schema: "public",
                table: "shared_list_items",
                columns: new[] { "list_id", "client_guid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shared_list_items_list_id_position",
                schema: "public",
                table: "shared_list_items",
                columns: new[] { "list_id", "position" });

            migrationBuilder.CreateIndex(
                name: "ix_shared_lists_couple_id_deleted_at_updated_at",
                schema: "public",
                table: "shared_lists",
                columns: new[] { "couple_id", "deleted_at", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_shared_lists_created_at",
                schema: "public",
                table: "shared_lists",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_shared_lists_created_by",
                schema: "public",
                table: "shared_lists",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_weekly_digests_couple_id_week_start",
                schema: "public",
                table: "weekly_digests",
                columns: new[] { "couple_id", "week_start" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_weekly_digests_created_at",
                schema: "public",
                table: "weekly_digests",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_year_capsules_couple_id_year",
                schema: "public",
                table: "year_capsules",
                columns: new[] { "couple_id", "year" });

            migrationBuilder.CreateIndex(
                name: "ix_year_capsules_created_at",
                schema: "public",
                table: "year_capsules",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_year_capsules_created_by",
                schema: "public",
                table: "year_capsules",
                column: "created_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hugs",
                schema: "public");

            migrationBuilder.DropTable(
                name: "shared_list_items",
                schema: "public");

            migrationBuilder.DropTable(
                name: "weekly_digests",
                schema: "public");

            migrationBuilder.DropTable(
                name: "year_capsules",
                schema: "public");

            migrationBuilder.DropTable(
                name: "shared_lists",
                schema: "public");
        }
    }
}
