using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Social;

namespace Vitta.Persistence.Configurations;

internal sealed class SocialSettingsConfiguration : IEntityTypeConfiguration<SocialSettings>
{
    public void Configure(EntityTypeBuilder<SocialSettings> b)
    {
        b.ToTable("social_settings");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.Property(x => x.InsurerIdsText).HasMaxLength(1200).IsRequired();
        b.Property(x => x.InsuranceTypesText).HasMaxLength(300).IsRequired();
        b.Property(x => x.GeneralTopicsText).HasMaxLength(4000).IsRequired();
        b.Property(x => x.WeekdaysText).HasMaxLength(20).IsRequired();
        b.Property(x => x.Tone).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.HashtagsText).HasMaxLength(500).IsRequired();
        b.Property(x => x.DefaultChannelsText).HasMaxLength(100).IsRequired();
        // Corretoras que ja tinham preferencias passam a usar fotos (true e o "nao informado" do EF).
        b.Property(x => x.UsePhotos).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.BirthdayMessage).HasMaxLength(Vitta.Domain.Social.SocialSettings.BirthdayMessageMax);
        b.Ignore(x => x.EffectiveBirthdayMessage);
        b.Ignore(x => x.InsurerIds);
        b.Ignore(x => x.InsuranceTypes);
        b.Ignore(x => x.GeneralTopics);
        b.Ignore(x => x.Weekdays);
        b.Ignore(x => x.Hashtags);
        b.Ignore(x => x.DefaultChannels);
        b.Ignore(x => x.DomainEvents);
    }
}

internal sealed class SocialAccountConfiguration : IEntityTypeConfiguration<SocialAccount>
{
    public void Configure(EntityTypeBuilder<SocialAccount> b)
    {
        b.ToTable("social_accounts");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.Channel }).IsUnique();
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ExternalId).HasMaxLength(200).IsRequired();
        b.Property(x => x.ParentExternalId).HasMaxLength(200);
        b.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
        b.Property(x => x.AccessTokenEnc).HasMaxLength(4000).IsRequired();
        b.Property(x => x.RefreshTokenEnc).HasMaxLength(4000);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Ignore(x => x.IsActive);
        b.Ignore(x => x.DomainEvents);
    }
}

internal sealed class SocialConnectRequestConfiguration : IEntityTypeConfiguration<SocialConnectRequest>
{
    public void Configure(EntityTypeBuilder<SocialConnectRequest> b)
    {
        b.ToTable("social_connect_requests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Network).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PayloadEnc).IsRequired();
    }
}

internal sealed class SocialPostConfiguration : IEntityTypeConfiguration<SocialPost>
{
    public void Configure(EntityTypeBuilder<SocialPost> b)
    {
        b.ToTable("social_posts");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TenantId, x.ScheduledFor });
        b.HasIndex(x => new { x.Status, x.ScheduledFor });
        b.Property(x => x.TopicKind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.TopicLabel).HasMaxLength(120).IsRequired();
        b.Property(x => x.Headline).HasMaxLength(SocialText.HeadlineMax).IsRequired();
        b.Property(x => x.Subtitle).HasMaxLength(SocialText.SubtitleMax);
        b.Property(x => x.Caption).HasMaxLength(SocialText.CaptionMax).IsRequired();
        b.Property(x => x.GoogleSummary).HasMaxLength(SocialText.GoogleSummaryMax);
        b.Property(x => x.HashtagsText).HasMaxLength(500).IsRequired();
        b.Property(x => x.ComplianceNotes).HasMaxLength(3000);
        b.Property(x => x.GeneratedBy).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PhotoQuery).HasMaxLength(SocialText.PhotoQueryMax);
        b.Property(x => x.PhotoRef).HasMaxLength(100);
        b.Property(x => x.PhotoCredit).HasMaxLength(120);
        b.Property(x => x.PhotoPageUrl).HasMaxLength(500);
        b.Ignore(x => x.HasPhoto);
        b.Ignore(x => x.Hashtags);
        b.Ignore(x => x.Channels);
        b.Ignore(x => x.ComplianceWarnings);
        b.Ignore(x => x.IsEditable);
        b.Ignore(x => x.DomainEvents);

        b.OwnsMany(x => x.Targets, t =>
        {
            t.ToTable("social_post_targets");
            t.WithOwner().HasForeignKey("PostId");
            t.HasKey(x => x.Id);
            // O Id nasce no dominio: sem isto o EF trata o alvo novo (canal adicionado ao editar) como existente e faz UPDATE.
            t.Property(x => x.Id).ValueGeneratedNever();
            t.HasIndex("PostId", nameof(SocialPostTarget.Channel)).IsUnique();
            t.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            t.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            t.Property(x => x.ExternalId).HasMaxLength(200);
            t.Property(x => x.Permalink).HasMaxLength(500);
            t.Property(x => x.LastError).HasMaxLength(500);
            t.Property(x => x.ContainerId).HasMaxLength(100);
        });
        b.Navigation(x => x.Targets).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SocialPostImageConfiguration : IEntityTypeConfiguration<SocialPostImage>
{
    public void Configure(EntityTypeBuilder<SocialPostImage> b)
    {
        b.ToTable("social_post_images");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PostId, x.Variant }).IsUnique();
        b.Property(x => x.Variant).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Data).IsRequired();
        b.HasOne<SocialPost>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SocialPostPhotoConfiguration : IEntityTypeConfiguration<SocialPostPhoto>
{
    public void Configure(EntityTypeBuilder<SocialPostPhoto> b)
    {
        b.ToTable("social_post_photos");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.PostId).IsUnique();
        b.Property(x => x.PhotoRef).HasMaxLength(100).IsRequired();
        b.Property(x => x.Data).IsRequired();
        b.HasOne<SocialPost>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Fila do WhatsApp (#33): um registro por post e cliente.</summary>
internal sealed class SocialPostDeliveryConfiguration : IEntityTypeConfiguration<SocialPostDelivery>
{
    public void Configure(EntityTypeBuilder<SocialPostDelivery> b)
    {
        b.ToTable("social_post_deliveries");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.PostId, x.ClientId }).IsUnique();
        b.HasIndex(x => new { x.PostId, x.ProspectId }).IsUnique();
        b.Ignore(x => x.ContactId);
        b.HasIndex(x => new { x.TenantId, x.UserId, x.At });
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.HasOne<SocialPost>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Vitta.Domain.Clients.Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Vitta.Domain.Prospects.Prospect>().WithMany().HasForeignKey(x => x.ProspectId).OnDelete(DeleteBehavior.Cascade);
    }
}
