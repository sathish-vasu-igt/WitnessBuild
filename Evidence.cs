using System.Security.Cryptography;
using System.Text;
using WitnessBuild;

static class Evidence
{
    public static void WriteHashes(Settings cfg)
    {
        var shaPath = Path.Combine(cfg.SecurityDir, "sha256sums.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(shaPath)!);
        var files = Directory.EnumerateFiles(cfg.RunDir, "*", SearchOption.AllDirectories)
                             .Where(p => !p.EndsWith("sha256sums.txt", StringComparison.OrdinalIgnoreCase))
                             .Where(p => !Path.GetFileName(p).StartsWith("~$", StringComparison.Ordinal))
                             .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                             .ToList();
        using var sw = new StreamWriter(shaPath, false, new UTF8Encoding(false));
        foreach (var f in files)
        {
            var hash = TrySha256File(f);
            if (hash is null) continue;
            var rel = Path.GetRelativePath(cfg.RunDir, f).Replace('\\', '/');
            sw.WriteLine($"{hash}  {rel}");
        }
    }

    /// <summary>
    /// Hashes a file, retrying briefly if another process (e.g. PowerPoint) still has it locked.
    /// Returns null and logs a warning instead of failing the whole run.
    /// </summary>
    private static string? TrySha256File(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return Sha256File(path); }
            catch (IOException ex) when (attempt < 5)
            {
                Console.WriteLine($"[warn] {Path.GetFileName(path)} is locked ({ex.Message.Trim()}) — retrying ({attempt}/5)...");
                Thread.Sleep(2000);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"[warn] Skipping hash for {path}: {ex.Message.Trim()}");
                return null;
            }
        }
    }

    public static string Sha256File(string path)
    {
        using var s = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s)).ToLowerInvariant();
    }
}