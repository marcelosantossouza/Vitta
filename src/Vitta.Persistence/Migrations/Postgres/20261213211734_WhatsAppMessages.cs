using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WhatsAppMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BirthdayMessage",
                schema: "vitta",
                table: "social_settings",
                type: "character varying(700)",
                maxLength: 700,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AcceptsMessages",
                schema: "vitta",
                table: "clients",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "client_messages",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Occasion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_messages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_client_messages_clients_ClientId",
                        column: x => x.ClientId,
                        principalSchema: "vitta",
                        principalTable: "clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_client_messages_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_client_messages_ClientId",
                schema: "vitta",
                table: "client_messages",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_client_messages_TenantId_ClientId_Occasion_Year_Channel",
                schema: "vitta",
                table: "client_messages",
                columns: new[] { "TenantId", "ClientId", "Occasion", "Year", "Channel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_messages",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "BirthdayMessage",
                schema: "vitta",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "AcceptsMessages",
                schema: "vitta",
                table: "clients");
        }
    }
}
