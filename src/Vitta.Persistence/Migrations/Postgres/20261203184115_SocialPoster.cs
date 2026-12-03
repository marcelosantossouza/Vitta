using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SocialPoster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "social_accounts",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ParentExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DisplayName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AccessTokenEnc = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    RefreshTokenEnc = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    TokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ConnectedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_accounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_accounts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_connect_requests",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Network = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PayloadEnc = table.Column<string>(type: "text", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_connect_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_connect_requests_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_posts",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduledFor = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TopicKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TopicLabel = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    InsurerId = table.Column<Guid>(type: "uuid", nullable: true),
                    Headline = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    Subtitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Caption = table.Column<string>(type: "character varying(1800)", maxLength: 1800, nullable: false),
                    GoogleSummary = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: true),
                    HashtagsText = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ComplianceNotes = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: true),
                    GeneratedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ArtVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_posts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_posts_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_settings",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    InsurerIdsText = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: false),
                    InsuranceTypesText = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    GeneralTopicsText = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    PostsPerWeek = table.Column<int>(type: "integer", nullable: false),
                    WeekdaysText = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PostTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Tone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HashtagsText = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DefaultChannelsText = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AutoGenerate = table.Column<bool>(type: "boolean", nullable: false),
                    AutoGenerateDays = table.Column<int>(type: "integer", nullable: false),
                    LastAutoGeneratedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_settings_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_post_images",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    Variant = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ArtVersion = table.Column<int>(type: "integer", nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_images", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_images_social_posts_PostId",
                        column: x => x.PostId,
                        principalSchema: "vitta",
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_social_post_images_tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "vitta",
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "social_post_targets",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ExternalId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Permalink = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ContainerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PostId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_social_post_targets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_social_post_targets_social_posts_PostId",
                        column: x => x.PostId,
                        principalSchema: "vitta",
                        principalTable: "social_posts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_social_accounts_TenantId_Channel",
                schema: "vitta",
                table: "social_accounts",
                columns: new[] { "TenantId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_connect_requests_TenantId",
                schema: "vitta",
                table: "social_connect_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_social_post_images_PostId_Variant",
                schema: "vitta",
                table: "social_post_images",
                columns: new[] { "PostId", "Variant" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_post_images_TenantId",
                schema: "vitta",
                table: "social_post_images",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_social_post_targets_PostId_Channel",
                schema: "vitta",
                table: "social_post_targets",
                columns: new[] { "PostId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_social_posts_Status_ScheduledFor",
                schema: "vitta",
                table: "social_posts",
                columns: new[] { "Status", "ScheduledFor" });

            migrationBuilder.CreateIndex(
                name: "IX_social_posts_TenantId_ScheduledFor",
                schema: "vitta",
                table: "social_posts",
                columns: new[] { "TenantId", "ScheduledFor" });

            migrationBuilder.CreateIndex(
                name: "IX_social_settings_TenantId",
                schema: "vitta",
                table: "social_settings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "social_accounts",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "social_connect_requests",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "social_post_images",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "social_post_targets",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "social_settings",
                schema: "vitta");

            migrationBuilder.DropTable(
                name: "social_posts",
                schema: "vitta");
        }
    }
}
