using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SiteHomeText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HomeSubtitle",
                schema: "vitta",
                table: "broker_site",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HomeTitle",
                schema: "vitta",
                table: "broker_site",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HomeSubtitle",
                schema: "vitta",
                table: "broker_site");

            migrationBuilder.DropColumn(
                name: "HomeTitle",
                schema: "vitta",
                table: "broker_site");
        }
    }
}
