using Microsoft.EntityFrameworkCore;
using Vitta.Application.Abstractions.Tenancy;

namespace Vitta.Persistence.Context;

/// <summary>PostgreSQL - banco de producao.</summary>
public sealed class PostgresVittaDbContext(DbContextOptions<PostgresVittaDbContext> options, ITenantContext tenant) : VittaDbContext(options, tenant)
{
    public const string Schema = "vitta";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        base.OnModelCreating(modelBuilder);
    }
}
