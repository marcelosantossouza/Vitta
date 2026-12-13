using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Vitta.Application.Abstractions.Platform;

namespace Vitta.Infrastructure.Platform;

/// <summary>
/// Le a pasta de backups (montada somente leitura na API: Backup__Directory=/backups). Backups: vitta-*.sql.gz.
/// Teste de restauracao: restore-test.json escrito por deploy/backup/restore-test.sh ({"at": "...", "ok": true, "message": "..."}).
/// </summary>
internal sealed class BackupStatusReader(IConfiguration configuration) : IBackupStatusReader
{
    public BackupStatus Read()
    {
        var dir = configuration["Backup:Directory"];
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            return new BackupStatus(false, null, null, 0, null, null, null);
        }

        var files = new DirectoryInfo(dir).GetFiles("vitta-*.sql.gz").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        var last = files.FirstOrDefault();
        DateTimeOffset? testAt = null;
        bool? testOk = null;
        string? testMessage = null;
        var testFile = Path.Combine(dir, "restore-test.json");
        if (File.Exists(testFile))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(testFile));
                var root = doc.RootElement;
                testAt = root.TryGetProperty("at", out var at) && at.TryGetDateTimeOffset(out var a) ? a : File.GetLastWriteTimeUtc(testFile);
                testOk = root.TryGetProperty("ok", out var ok) && ok.ValueKind is JsonValueKind.True;
                testMessage = root.TryGetProperty("message", out var m) ? m.GetString() : null;
            }
            catch (JsonException)
            {
                testAt = File.GetLastWriteTimeUtc(testFile);
                testOk = false;
                testMessage = "restore-test.json ilegível.";
            }
        }

        return new BackupStatus(true, last is null ? null : new DateTimeOffset(last.LastWriteTimeUtc, TimeSpan.Zero), last?.Length, files.Count,
            testAt, testOk, testMessage);
    }
}
