using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Imports;
using Vitta.Domain.Platform;

namespace Vitta.Persistence.Configurations;

internal sealed class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettings>
{
    public void Configure(EntityTypeBuilder<PlatformSettings> b)
    {
        b.ToTable("platform_settings");
        b.HasKey(x => x.Id);
        b.Property(x => x.AiProvider).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.AiModel).HasMaxLength(100);
        b.Property(x => x.AiEffort).HasMaxLength(10);
        b.Property(x => x.EmailFromName).HasMaxLength(80);
        b.Property(x => x.MetaAppMode).HasMaxLength(20);
        b.Property(x => x.SocialNotes).HasMaxLength(1000);
        b.Ignore(x => x.Plans);
        b.Property(x => x.PlanCatalog)
            .HasColumnName("Plans")
            .HasConversion(
                v => v == null ? null : JsonSerializer.Serialize(v, PlanJson.Options),
                v => v == null ? null : JsonSerializer.Deserialize<PlanCatalog>(v, PlanJson.Options),
                new ValueComparer<PlanCatalog?>(
                    (a, c) => JsonSerializer.Serialize(a, PlanJson.Options) == JsonSerializer.Serialize(c, PlanJson.Options),
                    v => v == null ? 0 : JsonSerializer.Serialize(v, PlanJson.Options).GetHashCode(),
                    v => v == null ? null : JsonSerializer.Deserialize<PlanCatalog>(JsonSerializer.Serialize(v, PlanJson.Options), PlanJson.Options)));
        b.Ignore(x => x.Billing);
        b.Property(x => x.BillingSettings)
            .HasColumnName("Billing")
            .HasConversion(
                v => v == null ? null : JsonSerializer.Serialize(v, PlanJson.Options),
                v => v == null ? null : JsonSerializer.Deserialize<BillingSettings>(v, PlanJson.Options),
                new ValueComparer<BillingSettings?>(
                    (a, c) => JsonSerializer.Serialize(a, PlanJson.Options) == JsonSerializer.Serialize(c, PlanJson.Options),
                    v => v == null ? 0 : JsonSerializer.Serialize(v, PlanJson.Options).GetHashCode(),
                    v => v == null ? null : JsonSerializer.Deserialize<BillingSettings>(JsonSerializer.Serialize(v, PlanJson.Options), PlanJson.Options)));
        b.Ignore(x => x.DomainEvents);
    }
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.ToTable("billing_subscriptions");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasIndex(x => x.ExternalId);
        b.HasIndex(x => x.CustomerId);
        b.Property(x => x.Gateway).HasMaxLength(20);
        b.Property(x => x.CustomerId).HasMaxLength(80);
        b.Property(x => x.ExternalId).HasMaxLength(80);
        b.Property(x => x.TaxId).HasMaxLength(14);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Cycle).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.Ignore(x => x.MonthlyEquivalent);
        b.HasOne<Domain.Tenants.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.ToTable("billing_invoices");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.ExternalId).IsUnique();
        b.HasIndex(x => x.TenantId);
        b.Property(x => x.ExternalId).HasMaxLength(80);
        b.Property(x => x.SubscriptionExternalId).HasMaxLength(80);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(12, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PayUrl).HasMaxLength(500);
        b.Property(x => x.ServiceInvoiceId).HasMaxLength(80);
        b.Property(x => x.ServiceInvoiceUrl).HasMaxLength(500);
        b.HasOne<Domain.Tenants.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LegalAcceptanceConfiguration : IEntityTypeConfiguration<LegalAcceptance>
{
    public void Configure(EntityTypeBuilder<LegalAcceptance> b)
    {
        b.ToTable("legal_acceptances");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId);
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Version).HasMaxLength(20);
        b.Property(x => x.Documents).HasMaxLength(100);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.Ip).HasMaxLength(64);
        b.Property(x => x.UserAgent).HasMaxLength(300);
        // Sem chave estrangeira: o aceite e prova e fica mesmo se a corretora for removida.
    }
}

internal static class PlanJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}

internal sealed class PlanUsageConfiguration : IEntityTypeConfiguration<PlanUsage>
{
    public void Configure(EntityTypeBuilder<PlanUsage> b)
    {
        b.ToTable("plan_usage");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.Month }).IsUnique();
        b.HasOne<Domain.Tenants.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ProposalConfiguration : IEntityTypeConfiguration<Proposal>
{
    public void Configure(EntityTypeBuilder<Proposal> b)
    {
        b.ToTable("proposals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(40).IsRequired();
        b.HasIndex(x => x.Token).IsUnique();
        b.Property(x => x.Number).HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CreatedBy).HasMaxLength(200).IsRequired();
        b.Property(x => x.DeclineReason).HasMaxLength(500);
        b.HasIndex(x => x.CreatedAt);
        b.Ignore(x => x.DomainEvents);
        b.OwnsOne(x => x.Lead, l =>
        {
            l.Property(p => p.BrokerName).HasColumnName("BrokerName").HasMaxLength(120).IsRequired();
            l.Property(p => p.ContactName).HasColumnName("ContactName").HasMaxLength(120).IsRequired();
            l.Property(p => p.Email).HasColumnName("Email").HasMaxLength(200).IsRequired();
            l.Property(p => p.Phone).HasColumnName("Phone").HasMaxLength(30);
            l.Property(p => p.ActivePolicies).HasColumnName("ActivePolicies");
            l.Property(p => p.Users).HasColumnName("Users");
            l.Property(p => p.Insurers).HasColumnName("Insurers").HasMaxLength(500);
            l.Property(p => p.WantsAi).HasColumnName("WantsAi");
            l.Property(p => p.WantsSocial).HasColumnName("WantsSocial");
        });
        b.Navigation(x => x.Lead).IsRequired();
        b.OwnsOne(x => x.Terms, t =>
        {
            t.Property(p => p.Tier).HasColumnName("Tier").HasConversion<string>().HasMaxLength(20);
            t.Property(p => p.Cycle).HasColumnName("Cycle").HasConversion<string>().HasMaxLength(20);
            t.Property(p => p.MonthlyPrice).HasColumnName("MonthlyPrice").HasPrecision(10, 2);
            t.Property(p => p.ExtraUsers).HasColumnName("ExtraUsers");
            t.Property(p => p.ExtraUserPrice).HasColumnName("ExtraUserPrice").HasPrecision(10, 2);
            t.Property(p => p.SetupFee).HasColumnName("SetupFee").HasPrecision(10, 2);
            t.Property(p => p.Founder).HasColumnName("Founder");
            t.Property(p => p.FounderMonths).HasColumnName("FounderMonths");
            t.Property(p => p.AnnualMonthsCharged).HasColumnName("AnnualMonthsCharged");
            t.Property(p => p.TrialDays).HasColumnName("TrialDays");
            t.Property(p => p.Notes).HasColumnName("Notes").HasMaxLength(2000);
            t.Ignore(p => p.MonthlyTotal);
            t.Ignore(p => p.AnnualTotal);
        });
        b.Navigation(x => x.Terms).IsRequired();
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("audit_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.ActorEmail).HasMaxLength(200).IsRequired();
        b.Property(x => x.Action).HasMaxLength(60).IsRequired();
        b.Property(x => x.Details).HasMaxLength(2000);
        b.HasIndex(x => x.CreatedAt);
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
    }
}

internal sealed class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> b)
    {
        b.ToTable("announcements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(120).IsRequired();
        b.Property(x => x.Body).HasMaxLength(5000).IsRequired();
        b.Property(x => x.CreatedBy).HasMaxLength(200).IsRequired();
        b.Ignore(x => x.DomainEvents);
    }
}

internal sealed class UsageCounterConfiguration : IEntityTypeConfiguration<UsageCounter>
{
    public void Configure(EntityTypeBuilder<UsageCounter> b)
    {
        b.ToTable("usage_counters");
        b.HasKey(x => x.Id);
        b.Property(x => x.Metric).HasMaxLength(40).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Month, x.Metric }).IsUnique();
    }
}

internal sealed class LibraryTemplateConfiguration : IEntityTypeConfiguration<LibraryTemplate>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<LibraryTemplate> b)
    {
        b.ToTable("library_templates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.SheetName).HasMaxLength(120);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.Kind, x.Name }).IsUnique();
        b.HasOne<Domain.Insurers.Insurer>().WithMany().HasForeignKey(x => x.InsurerId).OnDelete(DeleteBehavior.SetNull);
        b.Ignore(x => x.Columns);
        b.Property<List<ColumnMapping>>("_columns")
            .HasColumnName("Columns")
            .IsRequired()
            .HasConversion(
                v => JsonSerializer.Serialize(v, Json),
                v => JsonSerializer.Deserialize<List<ColumnMapping>>(v, Json) ?? new List<ColumnMapping>(),
                new ValueComparer<List<ColumnMapping>>(
                    (a, c) => a!.SequenceEqual(c!),
                    v => v.Aggregate(0, (h, m) => HashCode.Combine(h, m.GetHashCode())),
                    v => v.ToList()));
        b.Ignore(x => x.DomainEvents);
    }
}
