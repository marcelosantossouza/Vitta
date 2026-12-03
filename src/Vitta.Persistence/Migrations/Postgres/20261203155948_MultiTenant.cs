using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Vitta.Domain.Tenants;

#nullable disable

namespace Vitta.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class MultiTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ajustado a mao: TenantId entra com valor padrao = ARGleidson Corretora (corretora criada abaixo), entao
            // TODOS os dados que ja existem (inclusive usuarios) passam a ser dela numa so operacao.
            migrationBuilder.DropIndex(
                name: "IX_site_images_Kind",
                schema: "vitta",
                table: "site_images");

            migrationBuilder.DropIndex(
                name: "IX_referral_groups_Code",
                schema: "vitta",
                table: "referral_groups");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_InsurerId_ReferenceMonth",
                schema: "vitta",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_policies_InsurerId_PolicyNumber",
                schema: "vitta",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_import_templates_Kind_Name",
                schema: "vitta",
                table: "import_templates");

            migrationBuilder.DropIndex(
                name: "IX_clients_Cpf",
                schema: "vitta",
                table: "clients");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "users",
                type: "uuid",
                nullable: true,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "site_images",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "referral_groups",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "prospects",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "prospect_imports",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "portfolio_imports",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "policies",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "notification_settings",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "lead_capture_settings",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "import_templates",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "contact_logs",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "clients",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "broker_site",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "vitta",
                table: "ai_settings",
                type: "uuid",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.CreateTable(
                name: "tenants",
                schema: "vitta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.Id);
                });

            migrationBuilder.InsertData(
                schema: "vitta",
                table: "tenants",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Name", "Slug", "UpdatedAt" },
                values: new object[] { new Guid("0199a000-0000-7000-8000-0000000000b1"), new DateTimeOffset(new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "ARGleidson Corretora", "argleidson", null });

            migrationBuilder.CreateIndex(
                name: "IX_users_TenantId",
                schema: "vitta",
                table: "users",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_site_images_TenantId_Kind",
                schema: "vitta",
                table: "site_images",
                columns: new[] { "TenantId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_referral_groups_TenantId_Code",
                schema: "vitta",
                table: "referral_groups",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_prospects_TenantId",
                schema: "vitta",
                table: "prospects",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_prospect_imports_TenantId",
                schema: "vitta",
                table: "prospect_imports",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_InsurerId",
                schema: "vitta",
                table: "portfolio_imports",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_TenantId_InsurerId_ReferenceMonth",
                schema: "vitta",
                table: "portfolio_imports",
                columns: new[] { "TenantId", "InsurerId", "ReferenceMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_policies_InsurerId",
                schema: "vitta",
                table: "policies",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_policies_TenantId_InsurerId_PolicyNumber",
                schema: "vitta",
                table: "policies",
                columns: new[] { "TenantId", "InsurerId", "PolicyNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_settings_TenantId",
                schema: "vitta",
                table: "notification_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lead_capture_settings_TenantId",
                schema: "vitta",
                table: "lead_capture_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_templates_TenantId_Kind_Name",
                schema: "vitta",
                table: "import_templates",
                columns: new[] { "TenantId", "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contact_logs_TenantId",
                schema: "vitta",
                table: "contact_logs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_clients_TenantId_Cpf",
                schema: "vitta",
                table: "clients",
                columns: new[] { "TenantId", "Cpf" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_broker_site_Host",
                schema: "vitta",
                table: "broker_site",
                column: "Host",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_broker_site_TenantId",
                schema: "vitta",
                table: "broker_site",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_settings_TenantId",
                schema: "vitta",
                table: "ai_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenants_Slug",
                schema: "vitta",
                table: "tenants",
                column: "Slug",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_settings_tenants_TenantId",
                schema: "vitta",
                table: "ai_settings",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_broker_site_tenants_TenantId",
                schema: "vitta",
                table: "broker_site",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_clients_tenants_TenantId",
                schema: "vitta",
                table: "clients",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_contact_logs_tenants_TenantId",
                schema: "vitta",
                table: "contact_logs",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_import_templates_tenants_TenantId",
                schema: "vitta",
                table: "import_templates",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_lead_capture_settings_tenants_TenantId",
                schema: "vitta",
                table: "lead_capture_settings",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_notification_settings_tenants_TenantId",
                schema: "vitta",
                table: "notification_settings",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_policies_tenants_TenantId",
                schema: "vitta",
                table: "policies",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_portfolio_imports_tenants_TenantId",
                schema: "vitta",
                table: "portfolio_imports",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prospect_imports_tenants_TenantId",
                schema: "vitta",
                table: "prospect_imports",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prospects_tenants_TenantId",
                schema: "vitta",
                table: "prospects",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_referral_groups_tenants_TenantId",
                schema: "vitta",
                table: "referral_groups",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_site_images_tenants_TenantId",
                schema: "vitta",
                table: "site_images",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_users_tenants_TenantId",
                schema: "vitta",
                table: "users",
                column: "TenantId",
                principalSchema: "vitta",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // O padrao so serviu para os dados antigos: daqui em diante o TenantId sempre vem da aplicacao.
            migrationBuilder.Sql("ALTER TABLE vitta.users ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.site_images ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.referral_groups ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.prospects ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.prospect_imports ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.portfolio_imports ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.policies ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.notification_settings ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.lead_capture_settings ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.import_templates ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.contact_logs ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.clients ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.broker_site ALTER COLUMN \"TenantId\" DROP DEFAULT;");
            migrationBuilder.Sql("ALTER TABLE vitta.ai_settings ALTER COLUMN \"TenantId\" DROP DEFAULT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ai_settings_tenants_TenantId",
                schema: "vitta",
                table: "ai_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_broker_site_tenants_TenantId",
                schema: "vitta",
                table: "broker_site");

            migrationBuilder.DropForeignKey(
                name: "FK_clients_tenants_TenantId",
                schema: "vitta",
                table: "clients");

            migrationBuilder.DropForeignKey(
                name: "FK_contact_logs_tenants_TenantId",
                schema: "vitta",
                table: "contact_logs");

            migrationBuilder.DropForeignKey(
                name: "FK_import_templates_tenants_TenantId",
                schema: "vitta",
                table: "import_templates");

            migrationBuilder.DropForeignKey(
                name: "FK_lead_capture_settings_tenants_TenantId",
                schema: "vitta",
                table: "lead_capture_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_notification_settings_tenants_TenantId",
                schema: "vitta",
                table: "notification_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_policies_tenants_TenantId",
                schema: "vitta",
                table: "policies");

            migrationBuilder.DropForeignKey(
                name: "FK_portfolio_imports_tenants_TenantId",
                schema: "vitta",
                table: "portfolio_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_prospect_imports_tenants_TenantId",
                schema: "vitta",
                table: "prospect_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_prospects_tenants_TenantId",
                schema: "vitta",
                table: "prospects");

            migrationBuilder.DropForeignKey(
                name: "FK_referral_groups_tenants_TenantId",
                schema: "vitta",
                table: "referral_groups");

            migrationBuilder.DropForeignKey(
                name: "FK_site_images_tenants_TenantId",
                schema: "vitta",
                table: "site_images");

            migrationBuilder.DropForeignKey(
                name: "FK_users_tenants_TenantId",
                schema: "vitta",
                table: "users");

            migrationBuilder.DropTable(
                name: "tenants",
                schema: "vitta");

            migrationBuilder.DropIndex(
                name: "IX_users_TenantId",
                schema: "vitta",
                table: "users");

            migrationBuilder.DropIndex(
                name: "IX_site_images_TenantId_Kind",
                schema: "vitta",
                table: "site_images");

            migrationBuilder.DropIndex(
                name: "IX_referral_groups_TenantId_Code",
                schema: "vitta",
                table: "referral_groups");

            migrationBuilder.DropIndex(
                name: "IX_prospects_TenantId",
                schema: "vitta",
                table: "prospects");

            migrationBuilder.DropIndex(
                name: "IX_prospect_imports_TenantId",
                schema: "vitta",
                table: "prospect_imports");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_InsurerId",
                schema: "vitta",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_TenantId_InsurerId_ReferenceMonth",
                schema: "vitta",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_policies_InsurerId",
                schema: "vitta",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_policies_TenantId_InsurerId_PolicyNumber",
                schema: "vitta",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_notification_settings_TenantId",
                schema: "vitta",
                table: "notification_settings");

            migrationBuilder.DropIndex(
                name: "IX_lead_capture_settings_TenantId",
                schema: "vitta",
                table: "lead_capture_settings");

            migrationBuilder.DropIndex(
                name: "IX_import_templates_TenantId_Kind_Name",
                schema: "vitta",
                table: "import_templates");

            migrationBuilder.DropIndex(
                name: "IX_contact_logs_TenantId",
                schema: "vitta",
                table: "contact_logs");

            migrationBuilder.DropIndex(
                name: "IX_clients_TenantId_Cpf",
                schema: "vitta",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "IX_broker_site_Host",
                schema: "vitta",
                table: "broker_site");

            migrationBuilder.DropIndex(
                name: "IX_broker_site_TenantId",
                schema: "vitta",
                table: "broker_site");

            migrationBuilder.DropIndex(
                name: "IX_ai_settings_TenantId",
                schema: "vitta",
                table: "ai_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "users");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "site_images");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "referral_groups");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "prospects");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "prospect_imports");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "portfolio_imports");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "policies");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "notification_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "lead_capture_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "import_templates");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "contact_logs");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "broker_site");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "vitta",
                table: "ai_settings");

            migrationBuilder.CreateIndex(
                name: "IX_site_images_Kind",
                schema: "vitta",
                table: "site_images",
                column: "Kind",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_referral_groups_Code",
                schema: "vitta",
                table: "referral_groups",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_InsurerId_ReferenceMonth",
                schema: "vitta",
                table: "portfolio_imports",
                columns: new[] { "InsurerId", "ReferenceMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_policies_InsurerId_PolicyNumber",
                schema: "vitta",
                table: "policies",
                columns: new[] { "InsurerId", "PolicyNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_templates_Kind_Name",
                schema: "vitta",
                table: "import_templates",
                columns: new[] { "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_clients_Cpf",
                schema: "vitta",
                table: "clients",
                column: "Cpf",
                unique: true);
        }
    }
}
