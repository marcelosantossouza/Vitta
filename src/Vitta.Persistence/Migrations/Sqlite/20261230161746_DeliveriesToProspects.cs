using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class DeliveriesToProspects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                table: "social_post_deliveries",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "TEXT");

            migrationBuilder.AddColumn<Guid>(
                name: "ProspectId",
                table: "social_post_deliveries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AcceptsMessages",
                table: "prospects",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_PostId_ProspectId",
                table: "social_post_deliveries",
                columns: new[] { "PostId", "ProspectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_ProspectId",
                table: "social_post_deliveries",
                column: "ProspectId");

            migrationBuilder.AddForeignKey(
                name: "FK_social_post_deliveries_prospects_ProspectId",
                table: "social_post_deliveries",
                column: "ProspectId",
                principalTable: "prospects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_social_post_deliveries_prospects_ProspectId",
                table: "social_post_deliveries");

            migrationBuilder.DropIndex(
                name: "IX_social_post_deliveries_PostId_ProspectId",
                table: "social_post_deliveries");

            migrationBuilder.DropIndex(
                name: "IX_social_post_deliveries_ProspectId",
                table: "social_post_deliveries");

            migrationBuilder.DropColumn(
                name: "ProspectId",
                table: "social_post_deliveries");

            migrationBuilder.DropColumn(
                name: "AcceptsMessages",
                table: "prospects");

            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                table: "social_post_deliveries",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "TEXT",
                oldNullable: true);
        }
    }
}
