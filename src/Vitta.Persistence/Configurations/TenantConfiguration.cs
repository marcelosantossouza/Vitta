using Microsoft.EntityFrameworkCore;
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
        b.Ignore(x => x.DomainEvents);

        // Corretora que ja usava a Vitta: na migration MultiTenant todos os dados existentes passam a ser dela.
        b.HasData(new
        {
            Id = Tenant.DefaultId,
            Name = Tenant.DefaultName,
            Slug = Tenant.DefaultSlug,
            IsActive = true,
            CreatedAt = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero),
        });
    }
}
