using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace WitnessBuild.Stages;

/// <summary>
/// Stage 3: Trigger a Jenkins build, stream live console output, wait for completion,
/// and download artifacts. All evidence files are saved to the Jenkins directory.
/// </summary>
internal sealed class JenkinsBuildRunner : IDisposable
{
    private readonly Settings _cfg;
    private readonly JenkinsClient _jenkins;

    public JenkinsBuildRunner(Settings cfg)
    {
        _cfg = cfg;
        _jenkins = new JenkinsClient(cfg);
    }

    /// <summary>Result data produced by a completed build.</summary>
    internal readonly record struct BuildResult(
        int BuildNumber,
        string BuildUrl,
        string Result,
        DateTimeOffset BuildStart,
        TimeSpan BuildDuration,
        object? BuildInfo);

    /// <summary>
    /// Triggers the build and waits until an executor picks it up.
    /// </summary>
    public async Task<(int buildNumber, string buildUrl)> TriggerAndWaitForStartAsync()
    {
        Console.WriteLine($"> Triggering Jenkins build for job: {_cfg.JobPath}");
        var (_, queueId) = await _jenkins.TriggerBuildAsync();
        Console.WriteLine($"> Build queued (Queue ID: {queueId}). Waiting for executor...");

        var timeout = TimeSpan.FromSeconds(_cfg.BuildTimeoutSeconds);
        var (buildNumber, buildUrl) = await _jenkins.WaitForExecutableAsync(queueId, timeout);
        Console.WriteLine($"> Build #{buildNumber} started: {buildUrl}");

        await File.WriteAllTextAsync(Path.Combine(_cfg.JenkinsDir, "job_url.txt"), _jenkins.JobBaseUrl);
        await File.WriteAllTextAsync(Path.Combine(_cfg.JenkinsDir, "build_url.txt"), buildUrl);

        return (buildNumber, buildUrl);
    }

    /// <summary>
    /// Opens the Jenkins build console page in the browser (captured in recording).
    /// </summary>
    public static async Task OpenBuildConsoleAsync(string buildUrl)
    {
        var consoleUrl = $"{buildUrl.TrimEnd('/')}/console";
        Console.WriteLine($"> Opening Jenkins build console: {consoleUrl}");
        await OpenBrowserAsync(consoleUrl);
        await Task.Delay(3000);
        InputSimulator.SendCtrlEnd();
        await Task.Delay(2000);
        InputSimulator.SendCtrlEnd();
    }

    /// <summary>
    /// Waits for the build to complete, streams logs, and downloads artifacts.
    /// </summary>
    public async Task<BuildResult> WaitForCompletionAsync(int buildNumber, string buildUrl, DateTimeOffset buildStart)
    {
        var timeout = TimeSpan.FromSeconds(_cfg.BuildTimeoutSeconds);

        var consoleLogPath = Path.Combine(_cfg.JenkinsDir, "console.log");
        var consoleJsonlPath = Path.Combine(_cfg.JenkinsDir, "console.jsonl");
        Console.WriteLine($"> Streaming live console log to: {consoleLogPath}");
        var logStreamTask = Task.Run(() =>
            _jenkins.StreamConsoleLogAsync(buildNumber, consoleLogPath, consoleJsonlPath));

        Console.WriteLine($"> Waiting for build #{buildNumber} to finish (timeout: {_cfg.BuildTimeoutSeconds}s)...");
        var (result, buildInfo) = await _jenkins.WaitForResultAsync(buildNumber, timeout);
        await File.WriteAllTextAsync(
            Path.Combine(_cfg.JenkinsDir, "build_info.json"),
            JsonSerializer.Serialize(buildInfo, JsonOptions()));

        var buildDuration = DateTimeOffset.UtcNow - buildStart;
        Console.WriteLine($"> Jenkins build #{buildNumber} result: {result} (duration: {buildDuration:hh\\:mm\\:ss})");

        try { await logStreamTask.WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (TimeoutException) { Console.WriteLine("[warn] Log stream did not finish in time; continuing."); }

        Console.WriteLine("> Downloading build artifacts...");
        await _jenkins.DownloadArtifactsAsync(buildNumber, _cfg.ArtifactsDir);
        Console.WriteLine($"> Artifacts saved to: {_cfg.ArtifactsDir}");

        return new BuildResult(buildNumber, buildUrl, result, buildStart, buildDuration, buildInfo);
    }

    /// <summary>
    /// Opens the current build's main page and scrolls down to Build Artifacts section.
    /// </summary>
    public static async Task OpenBuildMainPageAsync(string buildUrl)
    {
        Console.WriteLine($"> Opening build page: {buildUrl}");
        await OpenBrowserAsync(buildUrl);
        await Task.Delay(4000);
        InputSimulator.SendCtrlEnd();
        await Task.Delay(2000);
    }

    /// <summary>
    /// Finds the make-*papush*.sh artifact URL from the current build.
    /// Reuses the existing <see cref="JenkinsClient"/> HTTP client.
    /// </summary>
    public async Task<(string? artifactUrl, string? fileName)> GetMakePapushArtifactUrlAsync(int buildNumber)
    {
        Console.WriteLine($"> Looking for make-*papush*.sh in build #{buildNumber} artifacts...");

        var apiUrl = $"{_jenkins.JobBaseUrl}/{buildNumber}/api/json?tree=artifacts[relativePath]";
        var json = await _jenkins.Http.GetStringAsync(apiUrl);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("artifacts", out var artifacts))
            return (null, null);

        foreach (var artifact in artifacts.EnumerateArray())
        {
            var relativePath = artifact.GetProperty("relativePath").GetString();
            if (relativePath is null) continue;

            var name = Path.GetFileName(relativePath);
            if (name.StartsWith("make-", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
            {
                var url = $"{_jenkins.JobBaseUrl}/{buildNumber}/artifact/{relativePath}";
                Console.WriteLine($"> ✔ Found artifact: {name}");
                Console.WriteLine($"   URL: {url}");
                return (url, name);
            }
        }

        Console.WriteLine("[warn] No make-*papush*.sh found in build artifacts.");
        return (null, null);
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private static async Task OpenBrowserAsync(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            await Task.Delay(3000);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Could not open browser for '{url}': {ex.Message}");
        }
    }

    private static JsonSerializerOptions JsonOptions() => new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public void Dispose() => _jenkins.Dispose();
}