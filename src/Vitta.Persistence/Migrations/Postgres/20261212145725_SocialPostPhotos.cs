using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SocialPostPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UsePhotos",
                schema: "vitta",
                table: "social_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoCredit",
                schema: "vitta",
                table: "social_posts",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoPageUrl",
                schema: "vitta",
                table: "social_posts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoQuery",
                schema: "vitta",
                table: "social_posts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoRef",
                schema: "vitta",
                table: "social_posts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "social_post_photos",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    PhotoRef = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_photos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_photos_social_posts_PostId",
                        column: x => x.PostId,
                        principalSchema: "vitta",
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_photos_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_social_post_photos_PostId",
                schema: "vitta",
                table: "social_post_photos",
                column: "PostId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_photos_TenantId",
                schema: "vitta",
                table: "social_post_photos",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_post_photos",
                schema: "vitta");

            migrationBuilder.DropColumn(
                name: "UsePhotos",
                schema: "vitta",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "PhotoCredit",
                schema: "vitta",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoPageUrl",
                schema: "vitta",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoQuery",
                schema: "vitta",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoRef",
                schema: "vitta",
                table: "social_posts");
        }
    }
}
