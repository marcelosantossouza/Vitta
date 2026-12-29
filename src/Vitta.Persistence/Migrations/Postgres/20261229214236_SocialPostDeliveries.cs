using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SocialPostDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_post_deliveries",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_deliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_deliveries_clients_ClientId",
                        column: x => x.ClientId,
                        principalSchema: "vitta",
                        principalTable: "clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_deliveries_social_posts_PostId",
                        column: x => x.PostId,
                        principalSchema: "vitta",
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_deliveries_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_ClientId",
                schema: "vitta",
                table: "social_post_deliveries",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_PostId_ClientId",
                schema: "vitta",
                table: "social_post_deliveries",
                columns: new[] { "PostId", "ClientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_deliveries_TenantId_UserId_At",
                schema: "vitta",
                table: "social_post_deliveries",
                columns: new[] { "TenantId", "UserId", "At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_post_deliveries",
                schema: "vitta");
        }
    }
}
