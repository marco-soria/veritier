using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VeriTier.Adapters.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FileComparisons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "file_comparisons",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    risk_assessment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    screening_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    list_number = table.Column<int>(type: "integer", nullable: false),
                    rule_version = table.Column<int>(type: "integer", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    new_hits = table.Column<int>(type: "integer", nullable: false),
                    compared_by = table.Column<Guid>(type: "uuid", nullable: false),
                    compared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_comparisons", x => x.id);
                    table.ForeignKey(
                        name: "fk_file_comparisons_customer_files_customer_file_id",
                        column: x => x.customer_file_id,
                        principalTable: "customer_files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_comparisons_risk_assessments_risk_assessment_id",
                        column: x => x.risk_assessment_id,
                        principalTable: "risk_assessments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_file_comparisons_screening_lists_screening_list_id",
                        column: x => x.screening_list_id,
                        principalTable: "screening_lists",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "file_comparison_hits",
                columns: table => new
                {
                    reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "C"),
                    file_comparison_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name_index = table.Column<int>(type: "integer", nullable: false),
                    sorted_text = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    token_alignment = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: false),
                    same_date_of_birth = table.Column<bool>(type: "boolean", nullable: false),
                    same_nationality = table.Column<bool>(type: "boolean", nullable: false),
                    novelty = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_comparison_hits", x => new { x.file_comparison_id, x.reference });
                    table.ForeignKey(
                        name: "fk_file_comparison_hits_file_comparisons_file_comparison_id",
                        column: x => x.file_comparison_id,
                        principalTable: "file_comparisons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_file_comparisons_customer_file_id",
                table: "file_comparisons",
                column: "customer_file_id");

            migrationBuilder.CreateIndex(
                name: "ix_file_comparisons_risk_assessment_id_screening_list_id",
                table: "file_comparisons",
                columns: new[] { "risk_assessment_id", "screening_list_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_file_comparisons_screening_list_id",
                table: "file_comparisons",
                column: "screening_list_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "file_comparison_hits");

            migrationBuilder.DropTable(
                name: "file_comparisons");
        }
    }
}
