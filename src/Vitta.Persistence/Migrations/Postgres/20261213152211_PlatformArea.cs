using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PlatformArea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.AddColumn<string>(
                name: "Modules",
                schema: "vitta",
                table: "tenants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "PrimaryAdminUserId",
                schema: "vitta",
                table: "tenants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "vitta",
                table: "tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            // Dados que ja existiam: suspensa continua suspensa; quem ja usa a Vitta fica com todos os modulos.
            migrationBuilder.Sql("UPDATE vitta.tenants SET \"Status\" = 'Suspended' WHERE \"IsActive\" = false;");
            migrationBuilder.Sql("UPDATE vitta.tenants SET \"Modules\" = 'PortfolioAi,SocialAi,SpreadsheetAi';");


            migrationBuilder.DropColumn(
                name: "IsActive",
                schema: "vitta",
                table: "tenants");


            migrationBuilder.AddColumn<string>(
                name: "ReplyTo",
                schema: "vitta",
                table: "notification_settings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Logo",
                schema: "vitta",
                table: "insurers",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoContentType",
                schema: "vitta",
                table: "insurers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoVersion",
                schema: "vitta",
                table: "insurers",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "announcements",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    ShowInApp = table.Column<bool>(type: "boolean", nullable: false),
                    ShowUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EmailsSent = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_announcements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_entries",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorEmail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Action = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "library_templates",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    InsurerId = table.Column<Guid>(type: "uuid", nullable: true),
                    SheetName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    HeaderRow = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Columns = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_library_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_library_templates_insurers_InsurerId",
                        column: x => x.InsurerId,
                        principalSchema: "vitta",
                        principalTable: "insurers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "platform_settings",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AiProvider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    AiModel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AiEffort = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    EmailFromName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    SocialSimulated = table.Column<bool>(type: "boolean", nullable: true),
                    MetaAppMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SocialNotes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "usage_counters",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Metric = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Count = table.Column<long>(type: "bigint", nullable: false),
                    InputTokens = table.Column<long>(type: "bigint", nullable: false),
                    OutputTokens = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usage_counters", x => x.Id);
                });

            migrationBuilder.UpdateData(
                schema: "vitta",
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000001"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                schema: "vitta",
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000002"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                schema: "vitta",
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000003"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.UpdateData(
                schema: "vitta",
                table: "insurers",
                keyColumn: "Id",
                keyValue: new Guid("0199a000-0000-7000-8000-000000000004"),
                columns: new[] { "Logo", "LogoContentType", "LogoVersion" },
                values: new object[] { null, null, 0 });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_CreatedAt",
                schema: "vitta",
                table: "audit_entries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_TenantId_CreatedAt",
                schema: "vitta",
                table: "audit_entries",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_library_templates_InsurerId",
                schema: "vitta",
                table: "library_templates",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_library_templates_Kind_Name",
                schema: "vitta",
                table: "library_templates",
                columns: new[] { "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_usage_counters_TenantId_Month_Metric",
                schema: "vitta",
                table: "usage_counters",
                columns: new[] { "TenantId", "Month", "Metric" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "announcements",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "audit_entries",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "library_templates",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "platform_settings",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "usage_counters",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "Modules",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "PrimaryAdminUserId",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "ReplyTo",
                schema: "vitta",
                table: "notification_settings");

            migrationBuilder.DropColumn(
                name: "Logo",
                schema: "vitta",
                table: "insurers");

            migrationBuilder.DropColumn(
                name: "LogoContentType",
                schema: "vitta",
                table: "insurers");

            migrationBuilder.DropColumn(
                name: "LogoVersion",
                schema: "vitta",
                table: "insurers");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                schema: "vitta",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
