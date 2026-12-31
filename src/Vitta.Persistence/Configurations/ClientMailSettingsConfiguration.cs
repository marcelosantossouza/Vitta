using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Settings;

namespace Vitta.Persistence.Configurations;

internal sealed class ClientMailSettingsConfiguration : IEntityTypeConfiguration<ClientMailSettings>
{
    public void Configure(EntityTypeBuilder<ClientMailSettings> b)
    {
        b.ToTable("client_mail_settings");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.Property(x => x.ChristmasMessage).HasMaxLength(ClientMailSettings.MessageMax);
        b.Property(x => x.NewYearMessage).HasMaxLength(ClientMailSettings.MessageMax);
        b.Ignore(x => x.AnyEnabled);
        b.Ignore(x => x.DomainEvents);
    }
}
