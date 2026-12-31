using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Users;

namespace Vitta.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(20);
        b.HasIndex(x => x.Email).IsUnique(); // login so com e-mail e senha: e-mail unico em toda a Vitta
        b.HasIndex(x => x.TenantId);
        b.Property(x => x.CalendarToken).HasMaxLength(64);
        b.HasIndex(x => x.CalendarToken).IsUnique();
        b.HasOne<Vitta.Domain.Tenants.Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
        // Na migration UserRoles, os usuarios que ja existiam (o administrador inicial) entram como Admin e ativos.
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.DomainEvents);
    }
}
