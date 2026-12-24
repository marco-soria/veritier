using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VeriTier.Adapters.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Decisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "next_review_on",
                table: "customer_files",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_file_decisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    statement = table.Column<bool>(type: "boolean", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_review_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_file_decisions", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_file_decisions_customer_files_customer_file_id",
                        column: x => x.customer_file_id,
                        principalTable: "customer_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_file_decisions_risk_assessments_risk_assessment_id",
                        column: x => x.risk_assessment_id,
                        principalTable: "risk_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_file_decisions_customer_file_id",
                table: "customer_file_decisions",
                column: "customer_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_file_decisions_risk_assessment_id",
                table: "customer_file_decisions",
                column: "risk_assessment_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_file_decisions");

            migrationBuilder.DropColumn(
                name: "next_review_on",
                table: "customer_files");
        }
    }
}
