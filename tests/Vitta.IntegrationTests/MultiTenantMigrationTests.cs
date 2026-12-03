using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Vitta.Domain.Tenants;

namespace Vitta.IntegrationTests;

/// <summary>Banco de antes da Vitta ser multi-corretora: depois da migration, tudo pertence a ARGleidson.</summary>
public sealed class MultiTenantMigrationTests : IDisposable
{
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task ExistingRows_GoToDefaultTenant()
    {
        await using (var ctx = _db.Context(null))
        {
            var migrations = ctx.Database.GetMigrations().ToList();
            var before = migrations[migrations.FindIndex(m => m.EndsWith("_MultiTenant", StringComparison.Ordinal)) - 1];
            await ctx.GetService<IMigrator>().MigrateAsync(before);
        }

        var tables = new[] { "users", "clients", "prospects", "referral_groups", "lead_capture_settings", "broker_site" };
        await using (var conn = new SqliteConnection(_db.ConnectionString))
        {
            await conn.OpenAsync();
            foreach (var table in tables)
            {
                await InsertDummyRowAsync(conn, table);
            }
        }

        await using (var ctx = _db.Context(null))
        {
            await ctx.Database.MigrateAsync();
        }

        await using var check = new SqliteConnection(_db.ConnectionString);
        await check.OpenAsync();
        foreach (var table in tables)
        {
            var cmd = check.CreateCommand();
            cmd.CommandText = $"""SELECT "TenantId" FROM "{table}" """;
            Assert.Equal(Tenant.DefaultId, Guid.Parse((string)(await cmd.ExecuteScalarAsync())!));
        }

        await using var tenantCtx = _db.Context(Tenant.DefaultId);
        Assert.Equal(1, await tenantCtx.Clients.CountAsync());
        Assert.Equal(1, await tenantCtx.Users.CountAsync());
        Assert.Equal("ARGleidson Corretora", (await tenantCtx.Tenants.SingleAsync()).Name);
    }

    /// <summary>Uma linha com valores quaisquer nas colunas obrigatorias (le o esquema da tabela).</summary>
    private static async Task InsertDummyRowAsync(SqliteConnection conn, string table)
    {
        var info = conn.CreateCommand();
        info.CommandText = $"PRAGMA table_info(\"{table}\")";
        var columns = new List<(string Name, string Type)>();
        await using (var reader = await info.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                if (reader.GetInt32(3) == 1 || reader.GetString(1) == "Id")
                {
                    columns.Add((reader.GetString(1), reader.GetString(2).ToUpperInvariant()));
                }
            }
        }

        var insert = conn.CreateCommand();
        insert.CommandText = $"INSERT INTO \"{table}\" ({string.Join(",", columns.Select(c => $"\"{c.Name}\""))}) " +
                             $"VALUES ({string.Join(",", columns.Select((_, i) => $"$p{i}"))})";
        for (var i = 0; i < columns.Count; i++)
        {
            var (name, type) = columns[i];
            insert.Parameters.AddWithValue($"$p{i}", name == "Id" ? Guid.NewGuid().ToString().ToUpperInvariant()
                : type.Contains("INT") ? 1
                : type.Contains("REAL") ? 0.0
                : type.Contains("BLOB") ? new byte[] { 1 }
                : "x");
        }

        await insert.ExecuteNonQueryAsync();
    }
}
