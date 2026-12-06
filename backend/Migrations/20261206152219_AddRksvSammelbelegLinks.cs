using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KasseAPI_Final.Migrations
{
    /// <inheritdoc />
    public partial class AddRksvSammelbelegLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "sammelbeleg_payment_id",
                table: "rksv_ausfall_episodes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "covered_by_sammelbeleg_payment_id",
                table: "payment_details",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "rksv_ausfall_episode_id",
                table: "payment_details",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "sammelbeleg_payment_id",
                table: "rksv_ausfall_episodes");

            migrationBuilder.DropColumn(
                name: "covered_by_sammelbeleg_payment_id",
                table: "payment_details");

            migrationBuilder.DropColumn(
                name: "rksv_ausfall_episode_id",
                table: "payment_details");
        }
    }
}
