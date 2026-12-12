using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class SocialPostPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UsePhotos",
                table: "social_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoCredit",
                table: "social_posts",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoPageUrl",
                table: "social_posts",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoQuery",
                table: "social_posts",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoRef",
                table: "social_posts",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "social_post_photos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PostId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PhotoRef = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_photos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_photos_social_posts_PostId",
                        column: x => x.PostId,
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_photos_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_social_post_photos_PostId",
                table: "social_post_photos",
                column: "PostId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_photos_TenantId",
                table: "social_post_photos",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_post_photos");

            migrationBuilder.DropColumn(
                name: "UsePhotos",
                table: "social_settings");

            migrationBuilder.DropColumn(
                name: "PhotoCredit",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoPageUrl",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoQuery",
                table: "social_posts");

            migrationBuilder.DropColumn(
                name: "PhotoRef",
                table: "social_posts");
        }
    }
}
