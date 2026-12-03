using Microsoft.EntityFrameworkCore;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Persistence.Context;

namespace Vitta.IntegrationTests;

/// <summary>SQLite em arquivo temporario, com as migrations reais aplicadas. Apagado no Dispose.</summary>
public sealed class TestDatabase : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"vitta-test-{Guid.NewGuid():N}.db");

    public string ConnectionString => $"Data Source={Path};Pooling=False";

    /// <summary>Contexto com a corretora informada (nula = sem corretora, como o login ou o superadmin).</summary>
    public SqliteVittaDbContext Context(Guid? tenantId)
    {
        var tenant = new TenantContext();
        tenant.Use(tenantId);
        return new SqliteVittaDbContext(new DbContextOptionsBuilder<SqliteVittaDbContext>().UseSqlite(ConnectionString).Options, tenant);
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(Path + suffix);
        }
    }
}
