using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Duet.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class Expenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "expenses",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    couple_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    category = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    spent_on = table.Column<DateOnly>(type: "date", nullable: false),
                    client_guid = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expenses", x => x.id);
                    table.CheckConstraint("CK_expenses_amount", "amount > 0 AND amount <= 1000000000");
                    table.CheckConstraint("CK_expenses_category_len", "category IS NULL OR char_length(category) <= 64");
                    table.CheckConstraint("CK_expenses_note_len", "note IS NULL OR char_length(note) <= 500");
                    table.ForeignKey(
                        name: "fk_expenses_couples_couple_id",
                        column: x => x.couple_id,
                        principalSchema: "public",
                        principalTable: "couples",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_expenses_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "public",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "ix_expenses_couple_id_client_guid",
                schema: "public",
                table: "expenses",
                columns: new[] { "couple_id", "client_guid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expenses_couple_id_deleted_at_spent_on",
                schema: "public",
                table: "expenses",
                columns: new[] { "couple_id", "deleted_at", "spent_on" });

            migrationBuilder.CreateIndex(
                name: "ix_expenses_created_at",
                schema: "public",
                table: "expenses",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_expenses_created_by",
                schema: "public",
                table: "expenses",
                column: "created_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "expenses",
                schema: "public");
        }
    }
}
