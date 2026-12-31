using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class ClientMails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Error",
                table: "client_messages",
                type: "TEXT",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "client_messages",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Sent");

            migrationBuilder.CreateTable(
                name: "client_mail_settings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BirthdayEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ChristmasEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    NewYearEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ChristmasMessage = table.Column<string>(type: "TEXT", maxLength: 700, nullable: true),
                    NewYearMessage = table.Column<string>(type: "TEXT", maxLength: 700, nullable: true),
                    SendAt = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_mail_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_client_mail_settings_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_client_mail_settings_TenantId",
                table: "client_mail_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_mail_settings");

            migrationBuilder.DropColumn(
                name: "Error",
                table: "client_messages");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "client_messages");
        }
    }
}
