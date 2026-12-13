using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class PlatformArea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.AddColumn<string>(
                name: "Modules",
                table: "tenants",
                type: "TEXT",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "PrimaryAdminUserId",
                table: "tenants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "tenants",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            // Dados que ja existiam: suspensa continua suspensa; quem ja usa a Vitta fica com todos os modulos.
            migrationBuilder.Sql("UPDATE tenants SET Status = 'Suspended' WHERE IsActive = 0;");
            migrationBuilder.Sql("UPDATE tenants SET Modules = 'PortfolioAi,SocialAi,SpreadsheetAi';");


            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "tenants");


            migrationBuilder.AddColumn<string>(
                name: "ReplyTo",
                table: "notification_settings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Logo",
                table: "insurers",
                type: "BLOB",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoContentType",
                table: "insurers",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoVersion",
                table: "insurers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "announcements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "TEXT", maxLength: 5000, nullable: false),
                    ShowInApp = table.Column<bool>(type: "INTEGER", nullable: false),
                    ShowUntil = table.Column<long>(type: "INTEGER", nullable: true),
                    EmailsSent = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_announcements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ActorEmail = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Action = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Details = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "library_templates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    InsurerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SheetName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    HeaderRow = table.Column<int>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Columns = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_library_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_library_templates_insurers_InsurerId",
                        column: x => x.InsurerId,
                        principalTable: "insurers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "platform_settings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AiProvider = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    AiModel = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    AiEffort = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    EmailFromName = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    SocialSimulated = table.Column<bool>(type: "INTEGER", nullable: true),
                    MetaAppMode = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    SocialNotes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "usage_counters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Month = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Metric = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Count = table.Column<long>(type: "INTEGER", nullable: false),
                    InputTokens = table.Column<long>(type: "INTEGER", nullable: false),
                    OutputTokens = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usage_counters", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000001"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000002"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000003"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000004"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_CreatedAt",
                table: "audit_entries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_TenantId_CreatedAt",
                table: "audit_entries",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_library_templates_InsurerId",
                table: "library_templates",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_library_templates_Kind_Name",
                table: "library_templates",
                columns: new[] { "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_usage_counters_TenantId_Month_Metric",
                table: "usage_counters",
                columns: new[] { "TenantId", "Month", "Metric" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "announcements");

            migrationBuilder.DropTable(
                name: "audit_entries");

            migrationBuilder.DropTable(
                name: "library_templates");

            migrationBuilder.DropTable(
                name: "platform_settings");

            migrationBuilder.DropTable(
                name: "usage_counters");

            migrationBuilder.DropColumn(
                name: "Modules",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "PrimaryAdminUserId",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "ReplyTo",
                table: "notification_settings");

            migrationBuilder.DropColumn(
                name: "Logo",
                table: "insurers");

            migrationBuilder.DropColumn(
                name: "LogoContentType",
                table: "insurers");

            migrationBuilder.DropColumn(
                name: "LogoVersion",
                table: "insurers");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "tenants",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }
    }
}
