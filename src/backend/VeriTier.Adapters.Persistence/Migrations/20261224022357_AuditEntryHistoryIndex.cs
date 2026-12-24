using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VeriTier.Adapters.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditEntryHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_entity_id_sequence",
                table: "audit_entries",
                columns: new[] { "entity_id", "sequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_audit_entries_entity_id_sequence",
                table: "audit_entries");
        }
    }
}
