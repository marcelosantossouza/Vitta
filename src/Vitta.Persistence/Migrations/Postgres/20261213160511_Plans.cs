using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class Plans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingCycle",
                schema: "vitta",
                table: "tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Monthly");

            migrationBuilder.AddColumn<decimal>(
                name: "FounderPrice",
                schema: "vitta",
                table: "tenants",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FounderUntil",
                schema: "vitta",
                table: "tenants",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plan",
                schema: "vitta",
                table: "tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TrialEndsAt",
                schema: "vitta",
                table: "tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plans",
                schema: "vitta",
                table: "platform_settings",
                type: "text",
                nullable: true);

            // Corretoras que ja usavam a Vitta: plano Grande (nada some) e prospeccao/indicacoes/captacao, que antes era livre.
            migrationBuilder.Sql("UPDATE vitta.tenants SET \"Plan\" = 'Large';");
            migrationBuilder.Sql("UPDATE vitta.tenants SET \"Modules\" = CASE WHEN \"Modules\" = '' THEN 'Growth' ELSE \"Modules\" || ',Growth' END;");

            migrationBuilder.CreateTable(
                name: "plan_usage",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    ActivePolicies = table.Column<int>(type: "integer", nullable: false),
                    Users = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_usage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_plan_usage_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_plan_usage_TenantId_Month",
                schema: "vitta",
                table: "plan_usage",
                columns: new[] { "TenantId", "Month" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plan_usage",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "FounderPrice",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "FounderUntil",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Plan",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "TrialEndsAt",
                schema: "vitta",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "Plans",
                schema: "vitta",
                table: "platform_settings");
        }
    }
}
