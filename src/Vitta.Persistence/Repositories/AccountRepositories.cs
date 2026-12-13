using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Vitta.Domain.Common;
using Vitta.Domain.Platform;
using Vitta.Persistence.Context;

namespace Vitta.Persistence.Repositories;

internal sealed class LegalAcceptanceRepository(VittaDbContext db) : Application.Features.Platform.ILegalAcceptanceRepository
{
    public void Add(LegalAcceptance acceptance) => db.LegalAcceptances.Add(acceptance);

    public Task<bool> HasCurrentAsync(Guid tenantId, CancellationToken ct = default) =>
        db.LegalAcceptances.AnyAsync(a => a.TenantId == tenantId && a.Version == LegalDocuments.CurrentVersion, ct);

    public async Task<LegalAcceptance?> LatestAsync(Guid tenantId, CancellationToken ct = default) =>
        (await db.LegalAcceptances.AsNoTracking().Where(a => a.TenantId == tenantId).ToListAsync(ct)).MaxBy(a => a.AcceptedAt);
}

/// <summary>
/// Exporta tudo o que e da corretora (cada tabela com corretora vira um .json e um .csv) num .zip.
/// Usa o filtro global por corretora, entao so sai o que e dela. Segredos (tokens, senhas, chaves) e arquivos binarios ficam de fora.
/// </summary>
internal sealed class AccountExporter(VittaDbContext db) : Application.Features.Platform.IAccountExporter
{
    private static readonly string[] SecretWords = ["token", "secret", "password", "hash", "apikey", "key"];
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<byte[]> ExportAsync(Guid tenantId, string tenantName, CancellationToken ct = default)
    {
        var previous = db.ChangeTracker.QueryTrackingBehavior;
        db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        try
        {
            using var ms = new MemoryStream();
            var counts = new List<string>();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var types = db.Model.GetEntityTypes()
                    .Where(t => !t.IsOwned() && typeof(ITenantOwned).IsAssignableFrom(t.ClrType))
                    .OrderBy(t => t.GetTableName(), StringComparer.Ordinal);
                foreach (var type in types)
                {
                    var rows = Load(type.ClrType).Select(e => Row(type, e)).ToList();
                    var name = type.GetTableName() ?? type.ClrType.Name;
                    Write(zip, name, rows);
                    counts.Add($"{name}: {rows.Count}");
                }

                var users = await db.Users.Where(u => u.TenantId == tenantId).ToListAsync(ct);
                var userRows = users.Select(u => (IDictionary<string, object?>)new Dictionary<string, object?>
                {
                    ["Id"] = u.Id, ["Name"] = u.Name, ["Email"] = u.Email, ["Role"] = u.Role, ["Phone"] = u.Phone, ["IsActive"] = u.IsActive,
                    ["CreatedAt"] = u.CreatedAt, ["LastLoginAt"] = u.LastLoginAt,
                }).ToList();
                Write(zip, "users", userRows);
                counts.Add($"users: {userRows.Count}");

                var readme = zip.CreateEntry("LEIA-ME.txt");
                await using (var w = new StreamWriter(readme.Open(), new UTF8Encoding(true)))
                {
                    await w.WriteAsync(
                        $"Dados da corretora {tenantName} exportados da Vitta em {DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} (Brasília).\r\n\r\n"
                        + "Cada tabela vem em dois formatos: .csv (abre no Excel; separador ponto e vírgula) e .json (completo, com os campos agrupados).\r\n"
                        + "Ficam de fora: senhas, tokens das redes sociais, chaves e arquivos (logos, planilhas originais).\r\n\r\n"
                        + "Registros por tabela:\r\n" + string.Join("\r\n", counts) + "\r\n");
                }
            }

            return ms.ToArray();
        }
        finally
        {
            db.ChangeTracker.QueryTrackingBehavior = previous;
        }
    }

    private List<object> Load(Type clr)
    {
        var set = (IEnumerable)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(clr).Invoke(db, null)!;
        return set.Cast<object>().ToList();
    }

    private static bool IsSecret(string name)
    {
        var n = name.ToLowerInvariant();
        return SecretWords.Any(w => n.EndsWith(w, StringComparison.Ordinal) || n.Contains(w + "_", StringComparison.Ordinal))
            || n.Contains("token", StringComparison.Ordinal) || n.Contains("secret", StringComparison.Ordinal) || n.Contains("password", StringComparison.Ordinal);
    }

    private static IDictionary<string, object?> Row(IEntityType type, object entity)
    {
        var row = new Dictionary<string, object?>();
        foreach (var p in type.GetProperties().Where(p => !p.IsShadowProperty() && !IsSecret(p.Name) && p.ClrType != typeof(byte[])))
        {
            row[p.Name] = p.GetGetter().GetClrValue(entity);
        }

        foreach (var nav in type.GetNavigations().Where(n => n.TargetEntityType.IsOwned() && !IsSecret(n.Name)))
        {
            var value = nav.GetGetter().GetClrValue(entity);
            row[nav.Name] = value switch
            {
                null => null,
                IEnumerable items when nav.IsCollection => items.Cast<object>().Select(i => Row(nav.TargetEntityType, i)).ToList(),
                _ => Row(nav.TargetEntityType, value),
            };
        }

        return row;
    }

    private static void Write(ZipArchive zip, string name, IReadOnlyList<IDictionary<string, object?>> rows)
    {
        var json = zip.CreateEntry($"{name}.json");
        using (var s = json.Open())
        {
            JsonSerializer.Serialize(s, rows, Json);
        }

        var csv = zip.CreateEntry($"{name}.csv");
        using var w = new StreamWriter(csv.Open(), new UTF8Encoding(true));
        var columns = rows.SelectMany(r => r.Where(kv => kv.Value is not IEnumerable || kv.Value is string).Select(kv => kv.Key)).Distinct().ToList();
        w.WriteLine(string.Join(';', columns.Select(Escape)));
        foreach (var r in rows)
        {
            w.WriteLine(string.Join(';', columns.Select(c => Escape(Format(r.TryGetValue(c, out var v) ? v : null)))));
        }
    }

    private static string Format(object? v) => v switch
    {
        null => string.Empty,
        DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
        double m => m.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
        bool b => b ? "sim" : "não",
        IDictionary<string, object?> owned => JsonSerializer.Serialize(owned, Json).Replace("\n", " ", StringComparison.Ordinal),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? string.Empty,
    };

    private static string Escape(string s) => s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : s;
}
