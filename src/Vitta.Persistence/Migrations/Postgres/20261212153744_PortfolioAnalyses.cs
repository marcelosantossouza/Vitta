using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PortfolioAnalyses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnalysisEmailDisabled",
                schema: "vitta",
                table: "notification_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "portfolio_analyses",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReferenceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    MetricsJson = table.Column<string>(type: "text", nullable: false),
                    DataChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Summary = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    Highlights = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Attention = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    AiError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EmailStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Recipients = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EmailError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestedByName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolio_analyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portfolio_analyses_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_analyses_TenantId_CreatedAt",
                schema: "vitta",
                table: "portfolio_analyses",
                columns: new[] { "TenantId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portfolio_analyses",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "AnalysisEmailDisabled",
                schema: "vitta",
                table: "notification_settings");
        }
    }
}
