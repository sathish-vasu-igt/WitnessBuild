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
            var hash = Sha256File(f);
            var rel = Path.GetRelativePath(cfg.RunDir, f).Replace('\\', '/');
            sw.WriteLine($"{hash}  {rel}");
        }
    }

    public static string Sha256File(string path)
    {
        using var s = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s)).ToLowerInvariant();
    }
}