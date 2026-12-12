using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class PortfolioAnalyses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnalysisEmailDisabled",
                table: "notification_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "portfolio_analyses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Trigger = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ReferenceMonth = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    MetricsJson = table.Column<string>(type: "TEXT", nullable: false),
                    DataChangedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Summary = table.Column<string>(type: "TEXT", maxLength: 6000, nullable: true),
                    Highlights = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Attention = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Model = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    AiError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    EmailStatus = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Recipients = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    EmailError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    RequestedByName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolio_analyses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portfolio_analyses_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_analyses_TenantId_CreatedAt",
                table: "portfolio_analyses",
                columns: new[] { "TenantId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portfolio_analyses");

            migrationBuilder.DropColumn(
                name: "AnalysisEmailDisabled",
                table: "notification_settings");
        }
    }
}
