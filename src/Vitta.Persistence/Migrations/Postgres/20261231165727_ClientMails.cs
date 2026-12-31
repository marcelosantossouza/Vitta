using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class ClientMails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Error",
                schema: "vitta",
                table: "client_messages",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "vitta",
                table: "client_messages",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Sent");

            migrationBuilder.CreateTable(
                name: "client_mail_settings",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BirthdayEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ChristmasEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    NewYearEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ChristmasMessage = table.Column<string>(type: "character varying(700)", maxLength: 700, nullable: true),
                    NewYearMessage = table.Column<string>(type: "character varying(700)", maxLength: 700, nullable: true),
                    SendAt = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_mail_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_client_mail_settings_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_client_mail_settings_TenantId",
                schema: "vitta",
                table: "client_mail_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_mail_settings",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "Error",
                schema: "vitta",
                table: "client_messages");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "vitta",
                table: "client_messages");
        }
    }
}
