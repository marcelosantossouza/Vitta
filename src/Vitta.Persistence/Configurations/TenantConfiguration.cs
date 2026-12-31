using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Tenants;

namespace Vitta.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Slug).HasMaxLength(40).IsRequired();
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TenantStatus.Active);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Plan).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.BillingCycle).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Domain.Platform.BillingCycle.Monthly);
        b.Property(x => x.FounderPrice).HasPrecision(10, 2);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.Ignore(x => x.IsCanceled);
        b.Ignore(x => x.AiTurnedOff);
        b.Ignore(x => x.DomainEvents);

        // Modulos como texto ("PortfolioAi,SocialAi"): igual no SQLite e no Postgres.
        b.Ignore(x => x.Modules);
        b.Property<List<TenantModule>>("_modules")
            .HasColumnName("Modules")
            .HasMaxLength(500)
            .IsRequired()
            .HasConversion(
                v => string.Join(',', v),
                v => ParseModules(v),
                new ValueComparer<List<TenantModule>>((a, c) => a!.SequenceEqual(c!), v => v.Aggregate(0, (h, m) => HashCode.Combine(h, m)), v => v.ToList()));

        // (ParseModules ignora nomes desconhecidos, para um modulo removido nao quebrar a leitura.)
        // A corretora que ja usava a Vitta foi criada pela migration MultiTenant; nome e endereco sao dados editaveis
        // (nada fixo no codigo). Bancos novos ganham a corretora padrao pelo AdminUserSeeder (Tenancy:DefaultName/DefaultSlug).
    }

    private static List<TenantModule> ParseModules(string value)
    {
        var list = new List<TenantModule>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<TenantModule>(part, out var module))
            {
                list.Add(module);
            }
        }

        return list;
    }
}
