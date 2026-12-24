using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VeriTier.Adapters.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FileErasures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "file_erasures",
                columns: table => new
                {
                    customer_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    basis = table.Column<string>(type: "text", nullable: false),
                    started_on = table.Column<DateOnly>(type: "date", nullable: false),
                    policy_version = table.Column<int>(type: "integer", nullable: false),
                    erased_by = table.Column<Guid>(type: "uuid", nullable: false),
                    erased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    assessments = table.Column<int>(type: "integer", nullable: false),
                    decisions = table.Column<int>(type: "integer", nullable: false),
                    reviews = table.Column<int>(type: "integer", nullable: false),
                    comparisons = table.Column<int>(type: "integer", nullable: false),
                    case_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_erasures", x => x.customer_file_id);
                    table.ForeignKey(
                        name: "fk_file_erasures_customer_files_customer_file_id",
                        column: x => x.customer_file_id,
                        principalTable: "customer_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "file_erasures");
        }
    }
}
