using System;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using WitnessBuild;

namespace WitnessBuild.Stages;

/// <summary>
/// Stage 1: Verify ALL prerequisites BEFORE opening PowerPoint or starting any work.
///   - Output directories exist and are writable
///   - PPT save path is accessible (when PPT is enabled)
///   - Jenkins is reachable (when Jenkins is enabled)
///   - makepapush.sh downloaded from last successful build (when Jenkins is enabled)
///   - SSH key is set up for the Linux box (when Linux is enabled)
///   - Linux box is reachable (when Linux is enabled)
///   - Remote build folder verified/prepared (when Linux is enabled)
/// </summary>
internal sealed class PreFlightChecker
{
    private readonly Settings _cfg;

    /// <summary>
    /// After a successful <see cref="RunAsync"/>, holds the local path to the
    /// downloaded <c>makepapush.sh</c> artifact (or <c>null</c> if Jenkins is skipped).
    /// Later stages use this to generate a customized console script.
    /// </summary>
    public string? DownloadedMakePaPushPath { get; private set; }

    public PreFlightChecker(Settings cfg)
    {
        _cfg = cfg;
    }

    /// <summary>
    /// Runs every pre-flight check in order. Returns <c>true</c> when all pass.
    /// Skips checks for stages that are disabled in settings.
    /// </summary>
    public async Task<bool> RunAsync()
    {
        if (!VerifyAndCreateDirectories())
        {
            await Console.Error.WriteLineAsync("✖ One or more required directories could not be created. Aborting.");
            return false;
        }

        PrintDirectorySummary();

        // PPT path check
        if (!VerifyPptSavePath())
            return false;

        // Jenkins access check
        if (!await VerifyJenkinsAccessAsync())
            return false;
        Console.WriteLine("> ✔ Jenkins access verified.");

        // Download makepapush.sh from last successful build (non-fatal if unavailable)
        var localPath = await DownloadMakePaPushFromLastSuccessAsync(_cfg.JobPath);
        if (localPath is not null)
        {
            DownloadedMakePaPushPath = localPath;
            Console.WriteLine($"> ✔ makepapush.sh saved to: {localPath}");
        }
        else
        {
            Console.WriteLine("> ⚠ No prior artifact found — will be available after the build completes.");
        }

        // SSH/Linux checks
        await EnsureSshKeySetupAsync();

        if (_cfg.HasLinux)
        {
            if (!await VerifyLinuxAccessAsync())
                return false;

            Console.WriteLine("> ✔ Linux box access verified.");

            if (!await PrepareRemoteBuildFolderAsync())
                return false;
        }
        else
        {
            Console.WriteLine("> No Linux host configured — Linux checks skipped.");
        }

        return true;
    }

    // ── Directory verification ─────────────────────────────────────────────

    private bool VerifyAndCreateDirectories()
    {
        string[] requiredDirs =
        [
            _cfg.RunDir,
            _cfg.JenkinsDir,
            _cfg.ArtifactsDir,
            _cfg.ScriptsDir,
            _cfg.SecurityDir,
            _cfg.MediaDir
        ];

        foreach (var dir in requiredDirs)
        {
            if (!VerifyDirectoryAccess(dir))
                return false;
        }

        return true;
    }

    private void PrintDirectorySummary()
    {
        Console.WriteLine("> All output directories verified:");
        Console.WriteLine($"   RunDir       : {_cfg.RunDir}");
        Console.WriteLine($"   JenkinsDir   : {_cfg.JenkinsDir}");
        Console.WriteLine($"   ArtifactsDir : {_cfg.ArtifactsDir}");
        Console.WriteLine($"   ScriptsDir   : {_cfg.ScriptsDir}");
        Console.WriteLine($"   SecurityDir  : {_cfg.SecurityDir}");
        Console.WriteLine($"   MediaDir     : {_cfg.MediaDir}");
    }

    private bool VerifyPptSavePath()
    {
        var pptDir = Path.GetDirectoryName(_cfg.PptPath);
        if (!string.IsNullOrEmpty(pptDir) && !VerifyDirectoryAccess(pptDir))
        {
            Console.Error.WriteLine($"✖ PPT save path is not accessible: {pptDir}");
            return false;
        }
        return true;
    }

    private static bool VerifyDirectoryAccess(string path)
    {
        try
        {
            Directory.CreateDirectory(path);

            var probe = Path.Combine(path, $".probe_{Guid.NewGuid():N}");
            File.WriteAllText(probe, "access-check");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"✖ Cannot access directory '{path}': {ex.Message}");
            return false;
        }
    }

    // ── Jenkins verification ───────────────────────────────────────────────

    private async Task<bool> VerifyJenkinsAccessAsync()
    {
        var jenkins = new JenkinsClient(_cfg);
        try
        {
            var (ok, status) = await jenkins.VerifyAccessAsync();
            if (!ok)
            {
                await Console.Error.WriteLineAsync(
                    $"✖ Jenkins returned HTTP {(int)status} for {jenkins.JobBaseUrl}");
            }
            return ok;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            await Console.Error.WriteLineAsync($"✖ Cannot reach Jenkins: {ex.Message}");
            return false;
        }
    }

    // ── Jenkins makepapush.sh download ─────────────────────────────────────

    /// <summary>
    /// Queries the last successful build for <paramref name="jobPath"/>, locates
    /// the <c>make*papush*.sh</c> artifact under <c>tools/</c>, downloads it to
    /// <paramref name="scriptsDir"/>, and returns the local file path.
    /// Returns <c>null</c> on failure.
    /// </summary>
    public static async Task<string?> DownloadMakePaPushFromLastSuccessAsync(Settings cfg, string jobPath, string scriptsDir)
    {
        var jobBaseUrl = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, jobPath);
        using var jenkins = new JenkinsClient(cfg);

        try
        {
            Console.WriteLine($"> Querying last successful build artifacts for '{jobPath}'...");

            var apiUrl = $"{jobBaseUrl}/lastSuccessfulBuild/api/json?tree=number,result,artifacts[relativePath]";
            var json = await jenkins.Http.GetStringAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var buildNumber = root.GetProperty("number").GetInt32();
            var result = root.GetProperty("result").GetString() ?? "UNKNOWN";

            if (!root.TryGetProperty("artifacts", out var artifacts))
            {
                await Console.Error.WriteLineAsync(
                    $"✖ No artifacts found in last successful build #{buildNumber} of '{jobPath}'.");
                return null;
            }

            // Find the make*papush*.sh artifact under tools/
            string? relativePath = null;
            foreach (var artifact in artifacts.EnumerateArray())
            {
                var rp = artifact.GetProperty("relativePath").GetString();
                if (rp is not null &&
                    rp.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(rp).Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                    rp.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
                {
                    relativePath = rp;
                    break;
                }
            }

            if (relativePath is null)
            {
                await Console.Error.WriteLineAsync(
                    $"✖ No make*papush*.sh artifact found under tools/ in build #{buildNumber} ({result}).");
                return null;
            }

            Console.WriteLine($"   Found artifact: {relativePath} (build #{buildNumber}, {result})");

            // Download the artifact to ScriptsDir
            var downloadUrl = $"{jobBaseUrl}/lastSuccessfulBuild/artifact/{relativePath}";
            var fileName = Path.GetFileName(relativePath);
            var localPath = Path.Combine(scriptsDir, fileName);

            Console.WriteLine($"> Downloading {fileName} from Jenkins...");
            await using var stream = await jenkins.Http.GetStreamAsync(downloadUrl);
            await using var fs = File.Create(localPath);
            await stream.CopyToAsync(fs);

            return localPath;
        }
        catch (HttpRequestException ex)
        {
            await Console.Error.WriteLineAsync(
                $"✖ Failed to query/download artifact from '{jobPath}': {ex.Message}");
            return null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            await Console.Error.WriteLineAsync(
                $"✖ No successful build found for '{jobPath}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Downloads the <c>make*papush*.sh</c> artifact from a specific
    /// <paramref name="buildNumber"/> of <paramref name="jobPath"/>.
    /// Returns the local file path or <c>null</c> on failure.
    /// </summary>
    public static async Task<string?> DownloadMakePaPushByBuildNumberAsync(Settings cfg, string jobPath, int buildNumber, string scriptsDir)
    {
        var jobBaseUrl = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, jobPath);
        using var jenkins = new JenkinsClient(cfg);

        try
        {
            Console.WriteLine($"> Querying build #{buildNumber} artifacts for '{jobPath}'...");

            var apiUrl = $"{jobBaseUrl}/{buildNumber}/api/json?tree=number,result,artifacts[relativePath]";
            var json = await jenkins.Http.GetStringAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var result = root.GetProperty("result").GetString() ?? "UNKNOWN";

            if (!root.TryGetProperty("artifacts", out var artifacts))
            {
                await Console.Error.WriteLineAsync(
                    $"✖ No artifacts found in build #{buildNumber} ({result}) of '{jobPath}'.");
                return null;
            }

            // Find the make*papush*.sh artifact under tools/
            string? relativePath = null;
            foreach (var artifact in artifacts.EnumerateArray())
            {
                var rp = artifact.GetProperty("relativePath").GetString();
                if (rp is not null &&
                    rp.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(rp).Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                    rp.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
                {
                    relativePath = rp;
                    break;
                }
            }

            if (relativePath is null)
            {
                await Console.Error.WriteLineAsync(
                    $"✖ No make*papush*.sh artifact found under tools/ in build #{buildNumber} ({result}).");
                return null;
            }

            Console.WriteLine($"   Found artifact: {relativePath} (build #{buildNumber}, {result})");

            // Download the artifact to ScriptsDir
            var downloadUrl = $"{jobBaseUrl}/{buildNumber}/artifact/{relativePath}";
            var fileName = Path.GetFileName(relativePath);
            var localPath = Path.Combine(scriptsDir, fileName);

            Console.WriteLine($"> Downloading {fileName} from Jenkins build #{buildNumber}...");
            await using var stream = await jenkins.Http.GetStreamAsync(downloadUrl);
            await using var fs = File.Create(localPath);
            await stream.CopyToAsync(fs);

            return localPath;
        }
        catch (HttpRequestException ex)
        {
            await Console.Error.WriteLineAsync(
                $"✖ Failed to query/download artifact from build #{buildNumber}: {ex.Message}");
            return null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            await Console.Error.WriteLineAsync(
                $"✖ Build #{buildNumber} not found or invalid: {ex.Message}");
            return null;
        }
    }

    private Task<string?> DownloadMakePaPushFromLastSuccessAsync(string jobPath) =>
        DownloadMakePaPushFromLastSuccessAsync(_cfg, jobPath, _cfg.ScriptsDir);

    /// <summary>
    /// Queries the last successful build for the papush artifact URL without downloading.
    /// Returns (downloadUrl, fileName) or null if not found.
    /// </summary>
    public static async Task<(string Url, string FileName)?> FindArtifactUrlFromLastSuccessAsync(Settings cfg, string jobPath)
    {
        var jobBaseUrl = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, jobPath);
        using var jenkins = new JenkinsClient(cfg);
        var apiUrl = $"{jobBaseUrl}/lastSuccessfulBuild/api/json?tree=number,result,artifacts[relativePath]";
        var json = await jenkins.Http.GetStringAsync(apiUrl);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("artifacts", out var artifacts)) return null;
        foreach (var artifact in artifacts.EnumerateArray())
        {
            var rp = artifact.GetProperty("relativePath").GetString();
            if (rp is not null &&
                rp.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(rp).Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                rp.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"{jobBaseUrl}/lastSuccessfulBuild/artifact/{rp}";
                return (url, Path.GetFileName(rp));
            }
        }
        return null;
    }

    /// <summary>
    /// Queries a specific build for the papush artifact URL without downloading.
    /// Returns (downloadUrl, fileName) or null if not found.
    /// </summary>
    public static async Task<(string Url, string FileName)?> FindArtifactUrlByBuildNumberAsync(Settings cfg, string jobPath, int buildNumber)
    {
        var jobBaseUrl = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, jobPath);
        using var jenkins = new JenkinsClient(cfg);
        var apiUrl = $"{jobBaseUrl}/{buildNumber}/api/json?tree=number,result,artifacts[relativePath]";
        var json = await jenkins.Http.GetStringAsync(apiUrl);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("artifacts", out var artifacts)) return null;
        foreach (var artifact in artifacts.EnumerateArray())
        {
            var rp = artifact.GetProperty("relativePath").GetString();
            if (rp is not null &&
                rp.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(rp).Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                rp.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"{jobBaseUrl}/{buildNumber}/artifact/{rp}";
                return (url, Path.GetFileName(rp));
            }
        }
        return null;
    }

    // ── Linux verification ─────────────────────────────────────────────────

    private async Task<bool> VerifyLinuxAccessAsync()
    {
        try
        {
            using var tcp = new TcpClient();
            var connectTask = tcp.ConnectAsync(_cfg.LinuxHost!, 22);
            var completed = await Task.WhenAny(connectTask, Task.Delay(TimeSpan.FromSeconds(10)));

            if (completed == connectTask && tcp.Connected)
                return true;

            await Console.Error.WriteLineAsync(
                $"✖ Linux box '{_cfg.LinuxHost}:22' is not reachable (connection timed out).");
            return false;
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            await Console.Error.WriteLineAsync(
                $"✖ Cannot reach Linux box '{_cfg.LinuxHost}:22': {ex.Message}");
            return false;
        }
    }

    // ── SSH key setup ──────────────────────────────────────────────────────

    private async Task EnsureSshKeySetupAsync()
    {
        if (string.IsNullOrWhiteSpace(_cfg.LinuxHost) ||
            string.IsNullOrWhiteSpace(_cfg.LinuxUser))
            return;

        bool needsSetup = string.IsNullOrWhiteSpace(_cfg.LinuxKeyPath)
                       || !File.Exists(_cfg.LinuxKeyPath);

        if (needsSetup)
        {
            if (!string.IsNullOrWhiteSpace(_cfg.LinuxKeyPath))
                Console.WriteLine($"> SSH key file not found at: {_cfg.LinuxKeyPath}");

            Console.WriteLine("> Running automatic SSH key setup...");
            var resolvedKeyPath = await SshKeySetup.EnsureSshKeyAsync(_cfg.LinuxHost, _cfg.LinuxUser);

            if (resolvedKeyPath != null)
            {
                _cfg.LinuxKeyPath = resolvedKeyPath;
                Console.WriteLine($"> ✔ SSH key configured: {resolvedKeyPath}");
            }
            else
            {
                Console.WriteLine("[warn] SSH key setup failed. Linux steps will be skipped.");
            }
        }
        else
        {
            await VerifyOrRedeploySshKeyAsync();
        }
    }

    private async Task VerifyOrRedeploySshKeyAsync()
    {
        Console.WriteLine($"> SSH key found: {_cfg.LinuxKeyPath}");
        Console.WriteLine($"> Verifying SSH connectivity to {_cfg.LinuxUser}@{_cfg.LinuxHost}...");

        var connected = await SshKeySetup.VerifyConnectionAsync(
            _cfg.LinuxHost!, _cfg.LinuxUser!, _cfg.LinuxKeyPath!);

        if (!connected)
        {
            Console.WriteLine("> SSH key exists but connection failed. Re-deploying key...");
            var resolvedKeyPath = await SshKeySetup.EnsureSshKeyAsync(_cfg.LinuxHost!, _cfg.LinuxUser!);

            if (resolvedKeyPath != null)
            {
                _cfg.LinuxKeyPath = resolvedKeyPath;
                Console.WriteLine($"> ✔ SSH key re-configured: {resolvedKeyPath}");
            }
            else
            {
                Console.WriteLine("[warn] SSH key re-setup failed. Linux steps will be skipped.");
            }
        }
        else
        {
            Console.WriteLine("> ✔ SSH connection verified.");
        }
    }

    // ── Remote build folder preparation ────────────────────────────────────

    private async Task<bool> PrepareRemoteBuildFolderAsync()
    {
        var remoteRunDir = $"{_cfg.LinuxDestDir!.TrimEnd('/')}/{_cfg.RunId}";
        Console.WriteLine($"> Checking remote build folder: {_cfg.LinuxUser}@{_cfg.LinuxHost}:{remoteRunDir}");

        try
        {
            var (checkCode, checkOut, _) = await SshHelper.RunSshAsync(
                _cfg, $"test -d '{remoteRunDir}' && echo EXISTS || echo NOTFOUND");

            if (checkOut.Trim().Contains("EXISTS"))
            {
                Console.WriteLine($"   Remote folder already exists — deleting: {remoteRunDir}");
                var (delCode, _, delErr) = await SshHelper.RunSshAsync(
                    _cfg, $"rm -rf '{remoteRunDir}'");

                if (delCode != 0)
                {
                    await Console.Error.WriteLineAsync($"✖ Failed to delete remote folder: {delErr.Trim()}");
                    return false;
                }
                Console.WriteLine("   ✔ Old remote folder deleted.");
            }

            var (mkCode, _, mkErr) = await SshHelper.RunSshAsync(
                _cfg, $"mkdir -p '{remoteRunDir}/witness' '{remoteRunDir}/artifacts'");

            if (mkCode != 0)
            {
                await Console.Error.WriteLineAsync($"✖ Failed to create remote folder: {mkErr.Trim()}");
                return false;
            }

            Console.WriteLine($"> ✔ Remote build folder prepared: {remoteRunDir}");
            return true;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"✖ Remote folder preparation failed: {ex.Message}");
            return false;
        }
    }
}