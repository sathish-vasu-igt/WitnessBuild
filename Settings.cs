namespace WitnessBuild;

using System.Text.Json;

/// <summary>
/// All configuration properties for a Witness Build run.
/// Loading logic is in <see cref="SettingsLoader"/>.
/// </summary>
internal sealed class Settings
{
    // ── Jenkins ────────────────────────────────────────────────────────────

    public string JenkinsUrl { get; init; } = default!;
    public string JenkinsUser { get; init; } = default!;
    public string JenkinsToken { get; init; } = default!;
    public string JobPath { get; init; } = default!;
    public int BuildTimeoutSeconds { get; init; } = 7200;
    /// <summary>
    /// Whether to delete failed Jenkins builds for rollback.
    /// If false, failed builds are kept in Jenkins for analysis.
    /// </summary>
    public bool DeleteFailedBuilds { get; init; } = true;

    /// <summary>
    /// The base job path without the branch segment.
    /// e.g. "ACERESTCore/ACEREST.UmbrellaChart"
    /// </summary>
    public string JobBasePath { get; init; } = "";

    /// <summary>
    /// The branch segment of the job path (URL-encoded for Jenkins).
    /// e.g. "proto%2FFunctional-Testing", "develop", "main"
    /// </summary>
    public string JobBranch { get; init; } = "";

    /// <summary>
    /// Branch whose latest successful service builds feed the Umbrella Chart
    /// (e.g. "develop", "main", "release%2FACEREST_3.0"). Empty = auto from <see cref="JobBranch"/>.
    /// </summary>
    public string ServiceBranch { get; init; } = "";

    /// <summary>
    /// Per-service job/branch overrides for services whose Jenkins job name or branch
    /// differs from the convention (format: "param=Job@branch", one per line). Empty = none.
    /// </summary>
    public string ServiceOverrides { get; init; } = "";

    /// <summary>
    /// Values chosen in the UI for the job's own Jenkins parameters (e.g. SkipAPITests=true).
    /// Only parameters that exist on the selected job are sent; others keep Jenkins defaults.
    /// </summary>
    public IReadOnlyDictionary<string, string> JobParameters { get; init; } = new Dictionary<string, string>();

    // ── Paths ──────────────────────────────────────────────────────────────

    public string SysdevBase { get; init; } = Path.Combine(Environment.CurrentDirectory, "sysdev");
    public string RunId { get; init; } = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH-mm-ssZ");
    public string RunDir => Path.Combine(SysdevBase, "runs", RunId);
    public string JenkinsDir => Path.Combine(RunDir, "jenkins");
    public string ArtifactsDir => Path.Combine(JenkinsDir, "artifacts");
    public string ScriptsDir => Path.Combine(RunDir, "scripts");
    public string SecurityDir => Path.Combine(RunDir, "security");
    public string MediaDir => Path.Combine(RunDir, "media");
    public string PptPath => Path.Combine(RunDir, "witness.pptx");

    // ── General ────────────────────────────────────────────────────────────

    public string WitnessTitle { get; init; } = "Witness Build";
    public bool FfmpegFallback { get; init; } = true;
    public int RecordingDelayMs { get; init; } = 3000;

    // ── PPT Slide customization ────────────────────────────────────────────

    public string Slide1Title { get; init; } = "";
    public string Slide1Subtitle { get; init; } = "Run: {RunId}";
    public string Slide2Title { get; init; } = "Build #{BuildNumber} In Progress…";
    public string Slide2Subtitle { get; init; } = "Job: {JobPath}\nBuild: #{BuildNumber}\nStarted: {Timestamp}\n{BuildUrl}";
    public string Slide3Title { get; init; } = "Thank You";
    public string Slide3Subtitle { get; init; } = "Build #{BuildNumber} — {Result}\nDuration: {Duration}\n{Timestamp}";

    // ── PPT Design ─────────────────────────────────────────────────────────

    public string PptFontFamily { get; init; } = "Segoe UI";
    public int PptFontSize { get; init; } = 36;
    public string PptAccentColor { get; init; } = "#FFFFFF";     // title text hex
    public string PptBackgroundColor { get; init; } = "#202030"; // slide background hex
    public string PptTextColor { get; init; } = "#CCCCCC";       // subtitle text hex

    // ── SSH/SCP ────────────────────────────────────────────────────────────

    public string SshPath { get; init; } = "ssh";
    public string ScpPath { get; init; } = "scp";

    // SSH — used by both Custom Script tab and Run Pipeline
    public string? LinuxHost { get; init; }
    public string? LinuxUser { get; init; }
    public string? LinuxKeyPath { get; set; }
    public string? LinuxDestDir { get; init; }

    /// <summary>
    /// Released files (local or UNC paths, separated by ';' or new lines) that replace every
    /// same-named file the papush produced, e.g. a legacy image from the PA release share.
    /// The witness script copies them in visibly before hashing. Empty = papush output is used.
    /// </summary>
    public string ReleasedArtifacts { get; init; } = "";

    public IReadOnlyList<string> ReleasedArtifactPaths =>
        ReleasedArtifacts.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool HasLinux => !string.IsNullOrWhiteSpace(LinuxHost)
                         && !string.IsNullOrWhiteSpace(LinuxUser)
                         && !string.IsNullOrWhiteSpace(LinuxKeyPath)
                         && !string.IsNullOrWhiteSpace(LinuxDestDir);

    // ── Linux Script customization ─────────────────────────────────────────

    public string? LinuxWorkDir { get; init; }
    public string? LinuxProductName { get; init; }
    public string? LinuxPostCommands { get; init; }
    public string LinuxHashExtensions { get; init; } = "tar.gz,tgz";
    public int LinuxTypingDelayMs { get; init; } = 20;
    public int LinuxCommandPauseMs { get; init; } = 1000;
    public int LinuxPostExecPauseMs { get; init; } = 2000;
    public string? CustomScriptPath { get; init; }

    // ── Timing & Timeouts ──────────────────────────────────────────────────

    public int SshTimeoutSeconds { get; init; } = 120;
    public int ScpTimeoutSeconds { get; init; } = 600;
    public int JenkinsHttpTimeoutSeconds { get; init; } = 30;
    public int JenkinsPollIntervalSeconds { get; init; } = 5;
    public int FfmpegFramerate { get; init; } = 15;
    public int FfmpegStopTimeoutSeconds { get; init; } = 60;
    public int SlideHoldSeconds { get; init; } = 5;
    // ── AI / LLM ────────────────────────────────────────────────────────

    public string AiProvider { get; init; } = "None";         // None, Ollama, OpenAI, AzureOpenAI, AwsBedrock
    public string AiEndpoint { get; init; } = "http://localhost:11434";
    public string AiModel { get; init; } = "phi3:medium";
    public string AiApiKey { get; init; } = "";
    public string AiAzureApiVersion { get; init; } = "2024-02-01";
    public int    AiTimeoutSeconds { get; init; } = 60;
    public string AwsRegion { get; init; } = "us-east-1";
    public string AwsAccessKey { get; init; } = "";
    public string AwsSecretKey { get; init; } = "";

    /// <summary>Builds an <see cref="AiService.AiConfig"/> from the loaded settings.</summary>
    public AiService.AiConfig BuildAiConfig() => new()
    {
        Provider = Enum.TryParse<AiService.Provider>(AiProvider, true, out var p) ? p : AiService.Provider.None,
        Endpoint = AiEndpoint,
        Model    = AiModel,
        ApiKey   = AiApiKey,
        AzureApiVersion = AiAzureApiVersion,
        TimeoutSeconds  = AiTimeoutSeconds,
        AwsRegion   = AwsRegion,
        AwsAccessKey = AwsAccessKey,
        AwsSecretKey = AwsSecretKey
    };
    // ── Auto-discovery script settings ─────────────────────────────────────

    /// <summary>
    /// Root folder where the build places service artifacts for auto-discovery.
    /// e.g. "$HOME/make-acerest-installer/ACEREST3.0"
    /// </summary>
    public string LinuxPushFolder { get; init; } = "";

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Splits a full <paramref name="jobPath"/> into (basePath, branch).
    /// Assumes the last segment is the branch. If the job path has fewer
    /// than 2 segments, basePath is the full path and branch is empty.
    /// </summary>
    public static (string basePath, string branch) SplitJobPath(string jobPath)
    {
        var segments = jobPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            return (jobPath, "");

        var basePath = string.Join("/", segments[..^1]);
        var branch = segments[^1];
        return (basePath, branch);
    }

    /// <summary>
    /// Combines a base job path and branch into a full job path.
    /// </summary>
    public static string CombineJobPath(string basePath, string branch)
    {
        if (string.IsNullOrWhiteSpace(branch))
            return basePath;
        // Branch names from Jenkins may contain '/' (e.g. "proto/DAL-verification").
        // Encode '/' as '%2F' so the branch stays as a single path segment in Jenkins URLs.
        var encodedBranch = branch.Replace("/", "%2F");
        return $"{basePath.TrimEnd('/')}/{encodedBranch}";
    }

    /// <summary>
    /// Loads settings from appsettings.json.
    /// Delegates to <see cref="SettingsLoader"/> which uses Microsoft.Extensions.Configuration
    /// for proper hierarchical key support (e.g. Jenkins:Url, Stages:SkipPpt).
    /// </summary>
    public static Settings LoadFromEnv(bool enforceRequired = true) => SettingsLoader.LoadFromEnv(enforceRequired);
}