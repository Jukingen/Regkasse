using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KasseAPI_Final.Migrations
{
    /// <inheritdoc />
    public partial class AddRksvOutageReceiptFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_active_outage",
                table: "rksv_ausfall_episodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_outage_receipt",
                table: "receipts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "outage_flag",
                table: "payment_details",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_rksv_ausfall_episodes_tenant_id_cash_register_id_is_active_~",
                table: "rksv_ausfall_episodes",
                columns: new[] { "tenant_id", "cash_register_id", "is_active_outage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_rksv_ausfall_episodes_tenant_id_cash_register_id_is_active_~",
                table: "rksv_ausfall_episodes");

            migrationBuilder.DropColumn(
                name: "is_active_outage",
                table: "rksv_ausfall_episodes");

            migrationBuilder.DropColumn(
                name: "is_outage_receipt",
                table: "receipts");

            migrationBuilder.DropColumn(
                name: "outage_flag",
                table: "payment_details");
        }
    }
}
