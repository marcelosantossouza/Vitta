using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class Plans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingCycle",
                table: "tenants",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Monthly");

            migrationBuilder.AddColumn<double>(
                name: "FounderPrice",
                table: "tenants",
                type: "REAL",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FounderUntil",
                table: "tenants",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plan",
                table: "tenants",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TrialEndsAt",
                table: "tenants",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plans",
                table: "platform_settings",
                type: "TEXT",
                nullable: true);

            // Corretoras que ja usavam a Vitta: plano Grande (nada some) e prospeccao/indicacoes/captacao, que antes era livre.
            migrationBuilder.Sql("UPDATE tenants SET Plan = 'Large';");
            migrationBuilder.Sql("UPDATE tenants SET Modules = CASE WHEN Modules = '' THEN 'Growth' ELSE Modules || ',Growth' END;");

            migrationBuilder.CreateTable(
                name: "plan_usage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Month = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ActivePolicies = table.Column<int>(type: "INTEGER", nullable: false),
                    Users = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_usage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_plan_usage_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_plan_usage_TenantId_Month",
                table: "plan_usage",
                columns: new[] { "TenantId", "Month" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plan_usage");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "FounderPrice",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "FounderUntil",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Plan",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "TrialEndsAt",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Plans",
                table: "platform_settings");
        }
    }
}
