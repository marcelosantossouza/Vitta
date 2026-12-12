using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class PortfolioOccurrences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portfolio_occurrences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClientId = table.Column<Guid>(type: "TEXT", nullable: true),
                    HolderName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    HolderCpf = table.Column<string>(type: "TEXT", maxLength: 11, nullable: true),
                    InsurerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PolicyNumber = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    PolicyId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PortfolioChangeId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReferenceMonth = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Impact = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    ExpectedReturnMonth = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ExpectedRevenue = table.Column<double>(type: "REAL", precision: 12, scale: 2, nullable: true),
                    ReplacementPolicyId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReplacementPolicyNumber = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    MarkedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    MarkedByName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    UpdatedByName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolio_occurrences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portfolio_occurrences_clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_portfolio_occurrences_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_ClientId",
                table: "portfolio_occurrences",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_HolderCpf",
                table: "portfolio_occurrences",
                column: "HolderCpf");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_PortfolioChangeId",
                table: "portfolio_occurrences",
                column: "PortfolioChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_ReferenceMonth",
                table: "portfolio_occurrences",
                column: "ReferenceMonth");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_occurrences_TenantId",
                table: "portfolio_occurrences",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portfolio_occurrences");
        }
    }
}
