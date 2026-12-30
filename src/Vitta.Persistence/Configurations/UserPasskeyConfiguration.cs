using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Users;

namespace Vitta.Persistence.Configurations;

internal sealed class UserPasskeyConfiguration : IEntityTypeConfiguration<UserPasskey>
{
    public void Configure(EntityTypeBuilder<UserPasskey> b)
    {
        b.ToTable("user_passkeys");
        b.HasKey(x => x.Id);
        b.Property(x => x.CredentialId).HasMaxLength(1400).IsRequired();
        b.HasIndex(x => x.CredentialId).IsUnique();
        b.HasIndex(x => x.UserId);
        b.Property(x => x.DeviceName).HasMaxLength(60).IsRequired();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
