using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class TenantBrand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BrandChosenAt",
                table: "broker_site",
                type: "INTEGER",
                nullable: true);

            // Quem ja tinha trocado a cor do site ja escolheu a marca; quem ficou no verde do Vitta escolhe no proximo acesso.
            migrationBuilder.Sql("UPDATE broker_site SET BrandChosenAt = CreatedAt WHERE AccentColor <> '#0f6e5c';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BrandChosenAt",
                table: "broker_site");
        }
    }
}
