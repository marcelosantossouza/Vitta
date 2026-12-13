using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class TenantBrand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BrandChosenAt",
                schema: "vitta",
                table: "broker_site",
                type: "timestamp with time zone",
                nullable: true);

            // Quem ja tinha trocado a cor do site ja escolheu a marca; quem ficou no verde do Vitta escolhe no proximo acesso.
            migrationBuilder.Sql("UPDATE vitta.broker_site SET \"BrandChosenAt\" = \"CreatedAt\" WHERE \"AccentColor\" <> '#0f6e5c';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BrandChosenAt",
                schema: "vitta",
                table: "broker_site");
        }
    }
}
