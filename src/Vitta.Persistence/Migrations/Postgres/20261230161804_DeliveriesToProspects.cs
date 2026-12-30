using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class DeliveriesToProspects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                schema: "vitta",
                table: "social_post_deliveries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "ProspectId",
                schema: "vitta",
                table: "social_post_deliveries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AcceptsMessages",
                schema: "vitta",
                table: "prospects",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_PostId_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries",
                columns: new[] { "PostId", "ProspectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries",
                column: "ProspectId");

            migrationBuilder.AddForeignKey(
                name: "FK_social_post_deliveries_prospects_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries",
                column: "ProspectId",
                principalSchema: "vitta",
                principalTable: "prospects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_social_post_deliveries_prospects_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries");

            migrationBuilder.DropIndex(
                name: "IX_social_post_deliveries_PostId_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries");

            migrationBuilder.DropIndex(
                name: "IX_social_post_deliveries_ProspectId",
                schema: "vitta",
                table: "social_post_deliveries");

            migrationBuilder.DropColumn(
                name: "ProspectId",
                schema: "vitta",
                table: "social_post_deliveries");

            migrationBuilder.DropColumn(
                name: "AcceptsMessages",
                schema: "vitta",
                table: "prospects");

            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                schema: "vitta",
                table: "social_post_deliveries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
