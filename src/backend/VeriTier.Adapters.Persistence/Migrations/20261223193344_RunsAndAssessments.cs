using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VeriTier.Adapters.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RunsAndAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "points",
                table: "customer_files",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "submitted_at",
                table: "customer_files",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "submitted_by",
                table: "customer_files",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tier",
                table: "customer_files",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "evidence_hash",
                table: "audit_entries",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "format",
                table: "audit_entries",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "list_version",
                table: "audit_entries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "policy_version",
                table: "audit_entries",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "screening_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    screening_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    list_number = table.Column<int>(type: "integer", nullable: false),
                    rule_version = table.Column<int>(type: "integer", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    ran_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_screening_runs", x => x.id);
                    table.ForeignKey(
                        name: "fk_screening_runs_customer_files_customer_file_id",
                        column: x => x.customer_file_id,
                        principalTable: "customer_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_screening_runs_screening_lists_screening_list_id",
                        column: x => x.screening_list_id,
                        principalTable: "screening_lists",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "risk_assessments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    screening_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_version = table.Column<int>(type: "integer", nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false),
                    tier = table.Column<string>(type: "text", nullable: false),
                    rules = table.Column<string[]>(type: "text[]", nullable: false),
                    assessed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_risk_assessments", x => x.id);
                    table.ForeignKey(
                        name: "fk_risk_assessments_customer_files_customer_file_id",
                        column: x => x.customer_file_id,
                        principalTable: "customer_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_risk_assessments_screening_runs_screening_run_id",
                        column: x => x.screening_run_id,
                        principalTable: "screening_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "screening_run_hits",
                columns: table => new
                {
                    reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "C"),
                    screening_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name_index = table.Column<int>(type: "integer", nullable: false),
                    sorted_text = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    token_alignment = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    same_date_of_birth = table.Column<bool>(type: "boolean", nullable: false),
                    same_nationality = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_screening_run_hits", x => new { x.screening_run_id, x.reference });
                    table.ForeignKey(
                        name: "fk_screening_run_hits_screening_runs_screening_run_id",
                        column: x => x.screening_run_id,
                        principalTable: "screening_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "risk_contributions",
                columns: table => new
                {
                    position = table.Column<int>(type: "integer", nullable: false),
                    risk_assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factor = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: false),
                    causes = table.Column<string[]>(type: "text[]", nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_risk_contributions", x => new { x.risk_assessment_id, x.position });
                    table.ForeignKey(
                        name: "fk_risk_contributions_risk_assessments_risk_assessment_id",
                        column: x => x.risk_assessment_id,
                        principalTable: "risk_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_risk_assessments_customer_file_id",
                table: "risk_assessments",
                column: "customer_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_risk_assessments_screening_run_id",
                table: "risk_assessments",
                column: "screening_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_screening_runs_customer_file_id",
                table: "screening_runs",
                column: "customer_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_screening_runs_screening_list_id",
                table: "screening_runs",
                column: "screening_list_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "risk_contributions");

            migrationBuilder.DropTable(
                name: "screening_run_hits");

            migrationBuilder.DropTable(
                name: "risk_assessments");

            migrationBuilder.DropTable(
                name: "screening_runs");

            migrationBuilder.DropColumn(
                name: "points",
                table: "customer_files");

            migrationBuilder.DropColumn(
                name: "submitted_at",
                table: "customer_files");

            migrationBuilder.DropColumn(
                name: "submitted_by",
                table: "customer_files");

            migrationBuilder.DropColumn(
                name: "tier",
                table: "customer_files");

            migrationBuilder.DropColumn(
                name: "evidence_hash",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "format",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "list_version",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "policy_version",
                table: "audit_entries");
        }
    }
}
