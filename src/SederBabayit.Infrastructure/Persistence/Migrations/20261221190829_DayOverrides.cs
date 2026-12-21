using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SederBabayit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DayOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "day_overrides",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    is_added = table.Column<bool>(type: "boolean", nullable: false),
                    by_user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_day_overrides", x => x.id);
                    table.ForeignKey(
                        name: "fk_day_overrides_tasks_task_id",
                        column: x => x.task_id,
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_day_overrides_household_id_date",
                table: "day_overrides",
                columns: new[] { "household_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_day_overrides_task_id_date",
                table: "day_overrides",
                columns: new[] { "task_id", "date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "day_overrides");
        }
    }
}
