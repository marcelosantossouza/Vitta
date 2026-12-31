using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;

namespace Vitta.Persistence.Configurations;

internal sealed class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> b)
    {
        b.ToTable("clients");
        b.HasKey(x => x.Id);
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.SearchName).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.SearchName);
        b.Property(x => x.Cpf)
            .HasConversion(cpf => cpf.Value, value => Cpf.Create(value).Value)
            .HasMaxLength(11)
            .IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Cpf }).IsUnique();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(30);
        b.Property(x => x.AcceptsMessages).HasDefaultValue(true).HasSentinel(true);
        b.HasIndex(x => x.ReferralGroupId);
        b.Ignore(x => x.DomainEvents);
    }
}

/// <summary>Mensagens de ocasiao enviadas ao cliente (#25/#17): uma por cliente, ocasiao, ano e canal.</summary>
internal sealed class ClientMessageConfiguration : IEntityTypeConfiguration<Vitta.Domain.Clients.ClientMessage>
{
    public void Configure(EntityTypeBuilder<Vitta.Domain.Clients.ClientMessage> b)
    {
        b.ToTable("client_messages");
        b.HasKey(x => x.Id);
        b.Property(x => x.Occasion).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        // As mensagens que ja existiam (WhatsApp) foram todas enviadas.
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Vitta.Domain.Clients.MessageStatus.Sent)
            .HasSentinel((Vitta.Domain.Clients.MessageStatus)0);
        b.Property(x => x.Error).HasMaxLength(Vitta.Domain.Clients.ClientMessage.ErrorMax);
        b.HasIndex(x => new { x.TenantId, x.ClientId, x.Occasion, x.Year, x.Channel }).IsUnique();
        b.HasOne<Vitta.Domain.Clients.Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Cascade);
    }
}
