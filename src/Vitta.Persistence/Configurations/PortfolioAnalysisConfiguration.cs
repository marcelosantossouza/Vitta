using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vitta.Domain.Portfolio;

namespace Vitta.Persistence.Configurations;

internal sealed class PortfolioAnalysisConfiguration : IEntityTypeConfiguration<PortfolioAnalysis>
{
    public void Configure(EntityTypeBuilder<PortfolioAnalysis> b)
    {
        b.ToTable("portfolio_analyses");
        b.HasKey(x => x.Id);
        b.Property(x => x.Trigger).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.EmailStatus).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.MetricsJson).IsRequired(); // texto sem limite (alguns KB)
        b.Property(x => x.Summary).HasMaxLength(PortfolioAnalysis.MaxSummary);
        b.Property(x => x.Highlights).HasMaxLength(PortfolioAnalysis.MaxList);
        b.Property(x => x.Attention).HasMaxLength(PortfolioAnalysis.MaxList);
        b.Property(x => x.Model).HasMaxLength(120);
        b.Property(x => x.AiError).HasMaxLength(500);
        b.Property(x => x.Recipients).HasMaxLength(2000);
        b.Property(x => x.EmailError).HasMaxLength(500);
        b.Property(x => x.RequestedByName).HasMaxLength(120);
        b.HasIndex(x => new { x.TenantId, x.CreatedAt });
        b.Ignore(x => x.HighlightList);
        b.Ignore(x => x.AttentionList);
        b.Ignore(x => x.DomainEvents);
    }
}
