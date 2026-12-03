using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Vitta.Domain.Tenants;

#nullable disable

namespace Vitta.Persistence.Migrations.Sqlite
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
                table: "site_images");

            migrationBuilder.DropIndex(
                name: "IX_referral_groups_Code",
                table: "referral_groups");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_InsurerId_ReferenceMonth",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_policies_InsurerId_PolicyNumber",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_import_templates_Kind_Name",
                table: "import_templates");

            migrationBuilder.DropIndex(
                name: "IX_clients_Cpf",
                table: "clients");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "users",
                type: "TEXT",
                nullable: true,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "site_images",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "referral_groups",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "prospects",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "prospect_imports",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "portfolio_imports",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "policies",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "notification_settings",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "lead_capture_settings",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "import_templates",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "contact_logs",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "clients",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "broker_site",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "ai_settings",
                type: "TEXT",
                nullable: false,
                defaultValue: Tenant.DefaultId);

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "tenants",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Name", "Slug", "UpdatedAt" },
                values: new object[] { new Guid("0199a000-0000-7000-8000-0000000000b1"), 1309324345344000000L, true, "ARGleidson Corretora", "argleidson", null });

            migrationBuilder.CreateIndex(
                name: "IX_users_TenantId",
                table: "users",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_site_images_TenantId_Kind",
                table: "site_images",
                columns: new[] { "TenantId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_referral_groups_TenantId_Code",
                table: "referral_groups",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_prospects_TenantId",
                table: "prospects",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_prospect_imports_TenantId",
                table: "prospect_imports",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_InsurerId",
                table: "portfolio_imports",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_TenantId_InsurerId_ReferenceMonth",
                table: "portfolio_imports",
                columns: new[] { "TenantId", "InsurerId", "ReferenceMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_policies_InsurerId",
                table: "policies",
                column: "InsurerId");

            migrationBuilder.CreateIndex(
                name: "IX_policies_TenantId_InsurerId_PolicyNumber",
                table: "policies",
                columns: new[] { "TenantId", "InsurerId", "PolicyNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_settings_TenantId",
                table: "notification_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lead_capture_settings_TenantId",
                table: "lead_capture_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_templates_TenantId_Kind_Name",
                table: "import_templates",
                columns: new[] { "TenantId", "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contact_logs_TenantId",
                table: "contact_logs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_clients_TenantId_Cpf",
                table: "clients",
                columns: new[] { "TenantId", "Cpf" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_broker_site_Host",
                table: "broker_site",
                column: "Host",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_broker_site_TenantId",
                table: "broker_site",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_settings_TenantId",
                table: "ai_settings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenants_Slug",
                table: "tenants",
                column: "Slug",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_settings_tenants_TenantId",
                table: "ai_settings",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_broker_site_tenants_TenantId",
                table: "broker_site",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_clients_tenants_TenantId",
                table: "clients",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_contact_logs_tenants_TenantId",
                table: "contact_logs",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_import_templates_tenants_TenantId",
                table: "import_templates",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_lead_capture_settings_tenants_TenantId",
                table: "lead_capture_settings",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_notification_settings_tenants_TenantId",
                table: "notification_settings",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_policies_tenants_TenantId",
                table: "policies",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_portfolio_imports_tenants_TenantId",
                table: "portfolio_imports",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prospect_imports_tenants_TenantId",
                table: "prospect_imports",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prospects_tenants_TenantId",
                table: "prospects",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_referral_groups_tenants_TenantId",
                table: "referral_groups",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_site_images_tenants_TenantId",
                table: "site_images",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_users_tenants_TenantId",
                table: "users",
                column: "TenantId",
                principalTable: "tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // SQLite (so desenvolvimento): o padrao fica na coluna; a aplicacao sempre informa o TenantId.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ai_settings_tenants_TenantId",
                table: "ai_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_broker_site_tenants_TenantId",
                table: "broker_site");

            migrationBuilder.DropForeignKey(
                name: "FK_clients_tenants_TenantId",
                table: "clients");

            migrationBuilder.DropForeignKey(
                name: "FK_contact_logs_tenants_TenantId",
                table: "contact_logs");

            migrationBuilder.DropForeignKey(
                name: "FK_import_templates_tenants_TenantId",
                table: "import_templates");

            migrationBuilder.DropForeignKey(
                name: "FK_lead_capture_settings_tenants_TenantId",
                table: "lead_capture_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_notification_settings_tenants_TenantId",
                table: "notification_settings");

            migrationBuilder.DropForeignKey(
                name: "FK_policies_tenants_TenantId",
                table: "policies");

            migrationBuilder.DropForeignKey(
                name: "FK_portfolio_imports_tenants_TenantId",
                table: "portfolio_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_prospect_imports_tenants_TenantId",
                table: "prospect_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_prospects_tenants_TenantId",
                table: "prospects");

            migrationBuilder.DropForeignKey(
                name: "FK_referral_groups_tenants_TenantId",
                table: "referral_groups");

            migrationBuilder.DropForeignKey(
                name: "FK_site_images_tenants_TenantId",
                table: "site_images");

            migrationBuilder.DropForeignKey(
                name: "FK_users_tenants_TenantId",
                table: "users");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropIndex(
                name: "IX_users_TenantId",
                table: "users");

            migrationBuilder.DropIndex(
                name: "IX_site_images_TenantId_Kind",
                table: "site_images");

            migrationBuilder.DropIndex(
                name: "IX_referral_groups_TenantId_Code",
                table: "referral_groups");

            migrationBuilder.DropIndex(
                name: "IX_prospects_TenantId",
                table: "prospects");

            migrationBuilder.DropIndex(
                name: "IX_prospect_imports_TenantId",
                table: "prospect_imports");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_InsurerId",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_portfolio_imports_TenantId_InsurerId_ReferenceMonth",
                table: "portfolio_imports");

            migrationBuilder.DropIndex(
                name: "IX_policies_InsurerId",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_policies_TenantId_InsurerId_PolicyNumber",
                table: "policies");

            migrationBuilder.DropIndex(
                name: "IX_notification_settings_TenantId",
                table: "notification_settings");

            migrationBuilder.DropIndex(
                name: "IX_lead_capture_settings_TenantId",
                table: "lead_capture_settings");

            migrationBuilder.DropIndex(
                name: "IX_import_templates_TenantId_Kind_Name",
                table: "import_templates");

            migrationBuilder.DropIndex(
                name: "IX_contact_logs_TenantId",
                table: "contact_logs");

            migrationBuilder.DropIndex(
                name: "IX_clients_TenantId_Cpf",
                table: "clients");

            migrationBuilder.DropIndex(
                name: "IX_broker_site_Host",
                table: "broker_site");

            migrationBuilder.DropIndex(
                name: "IX_broker_site_TenantId",
                table: "broker_site");

            migrationBuilder.DropIndex(
                name: "IX_ai_settings_TenantId",
                table: "ai_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "users");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "site_images");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "referral_groups");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "prospects");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "prospect_imports");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "portfolio_imports");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "policies");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "notification_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "lead_capture_settings");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "import_templates");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "contact_logs");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "broker_site");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "ai_settings");

            migrationBuilder.CreateIndex(
                name: "IX_site_images_Kind",
                table: "site_images",
                column: "Kind",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_referral_groups_Code",
                table: "referral_groups",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_imports_InsurerId_ReferenceMonth",
                table: "portfolio_imports",
                columns: new[] { "InsurerId", "ReferenceMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_policies_InsurerId_PolicyNumber",
                table: "policies",
                columns: new[] { "InsurerId", "PolicyNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_templates_Kind_Name",
                table: "import_templates",
                columns: new[] { "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_clients_Cpf",
                table: "clients",
                column: "Cpf",
                unique: true);
        }
    }
}
