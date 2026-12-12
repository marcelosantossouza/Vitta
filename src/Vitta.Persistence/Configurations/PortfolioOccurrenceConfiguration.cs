using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Clients;
using Vitta.Domain.Portfolio;

namespace Vitta.Persistence.Configurations;

internal sealed class PortfolioOccurrenceConfiguration : IEntityTypeConfiguration<PortfolioOccurrence>
{
    public void Configure(EntityTypeBuilder<PortfolioOccurrence> b)
    {
        b.ToTable("portfolio_occurrences");
        b.HasKey(x => x.Id);
        b.Property(x => x.HolderName).HasMaxLength(200).IsRequired();
        b.Property(x => x.HolderCpf).HasMaxLength(11);
        b.Property(x => x.PolicyNumber).HasMaxLength(50);
        b.Property(x => x.ReplacementPolicyNumber).HasMaxLength(50);
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Impact).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(PortfolioOccurrence.MaxDescription);
        b.Property(x => x.ExpectedRevenue).HasPrecision(12, 2);
        b.Property(x => x.MarkedByName).HasMaxLength(120);
        b.Property(x => x.UpdatedByName).HasMaxLength(120);
        // Excluir o cliente apaga o historico dele (LGPD), como nos contatos.
        b.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.ClientId);
        b.HasIndex(x => x.HolderCpf);
        b.HasIndex(x => x.PortfolioChangeId);
        b.HasIndex(x => x.ReferenceMonth);
        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsDeferral);
    }
}
