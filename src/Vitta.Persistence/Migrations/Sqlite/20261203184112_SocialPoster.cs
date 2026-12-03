using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class SocialPoster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_accounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ParentExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    AccessTokenEnc = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    RefreshTokenEnc = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    TokenExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ConnectedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_accounts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_connect_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Network = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PayloadEnc = table.Column<string>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_connect_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_connect_requests_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_posts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ScheduledFor = table.Column<long>(type: "INTEGER", nullable: false),
                    TopicKind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    TopicLabel = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    InsurerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Headline = table.Column<string>(type: "TEXT", maxLength: 70, nullable: false),
                    Subtitle = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Caption = table.Column<string>(type: "TEXT", maxLength: 1800, nullable: false),
                    GoogleSummary = table.Column<string>(type: "TEXT", maxLength: 1300, nullable: true),
                    HashtagsText = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ComplianceNotes = table.Column<string>(type: "TEXT", maxLength: 3000, nullable: true),
                    GeneratedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ApprovedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    ArtVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_posts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_posts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_settings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InsurerIdsText = table.Column<string>(type: "TEXT", maxLength: 1200, nullable: false),
                    InsuranceTypesText = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    GeneralTopicsText = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    PostsPerWeek = table.Column<int>(type: "INTEGER", nullable: false),
                    WeekdaysText = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PostTime = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    Tone = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    HashtagsText = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    DefaultChannelsText = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    AutoGenerate = table.Column<bool>(type: "INTEGER", nullable: false),
                    AutoGenerateDays = table.Column<int>(type: "INTEGER", nullable: false),
                    LastAutoGeneratedOn = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_settings_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_post_images",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TenantId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PostId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Variant = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    ArtVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<byte[]>(type: "BLOB", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_images", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_images_social_posts_PostId",
                        column: x => x.PostId,
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_images_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_post_targets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    LastAttemptAt = table.Column<long>(type: "INTEGER", nullable: true),
                    NextAttemptAt = table.Column<long>(type: "INTEGER", nullable: true),
                    PublishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    ExternalId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Permalink = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ContainerId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PostId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_targets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_targets_social_posts_PostId",
                        column: x => x.PostId,
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_social_accounts_TenantId_Channel",
                table: "social_accounts",
                columns: new[] { "TenantId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_connect_requests_TenantId",
                table: "social_connect_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_social_post_images_PostId_Variant",
                table: "social_post_images",
                columns: new[] { "PostId", "Variant" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_images_TenantId",
                table: "social_post_images",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_social_post_targets_PostId_Channel",
                table: "social_post_targets",
                columns: new[] { "PostId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_posts_Status_ScheduledFor",
                table: "social_posts",
                columns: new[] { "Status", "ScheduledFor" });

            migrationBuilder.CreateIndex(
                name: "IX_social_posts_TenantId_ScheduledFor",
                table: "social_posts",
                columns: new[] { "TenantId", "ScheduledFor" });

            migrationBuilder.CreateIndex(
                name: "IX_social_settings_TenantId",
                table: "social_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_accounts");

            migrationBuilder.DropTable(
                name: "social_connect_requests");

            migrationBuilder.DropTable(
                name: "social_post_images");

            migrationBuilder.DropTable(
                name: "social_post_targets");

            migrationBuilder.DropTable(
                name: "social_settings");

            migrationBuilder.DropTable(
                name: "social_posts");
        }
    }
}
