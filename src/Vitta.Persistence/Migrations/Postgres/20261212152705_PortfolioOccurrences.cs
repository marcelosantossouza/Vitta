using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PortfolioOccurrences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portfolio_occurrences",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: true),
                    HolderName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    HolderCpf = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    InsurerId = table.Column<Guid>(type: "uuid", nullable: true),
                    PolicyNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: true),
                    PortfolioChangeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReferenceMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Impact = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ExpectedReturnMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpectedRevenue = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    ReplacementPolicyId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReplacementPolicyNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    MarkedById = table.Column<Guid>(type: "uuid", nullable: true),
                    MarkedByName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    UpdatedByName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolio_occurrences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portfolio_occurrences_clients_ClientId",
                        column: x => x.ClientId,
                        principalSchema: "vitta",
                        principalTable: "clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_portfolio_occurrences_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_ClientId",
                schema: "vitta",
                table: "portfolio_occurrences",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_HolderCpf",
                schema: "vitta",
                table: "portfolio_occurrences",
                column: "HolderCpf");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_PortfolioChangeId",
                schema: "vitta",
                table: "portfolio_occurrences",
                column: "PortfolioChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_ReferenceMonth",
                schema: "vitta",
                table: "portfolio_occurrences",
                column: "ReferenceMonth");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_TenantId",
                schema: "vitta",
                table: "portfolio_occurrences",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portfolio_occurrences",
                schema: "vitta");
        }
    }
}
