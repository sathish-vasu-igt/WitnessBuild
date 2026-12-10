using Microsoft.Extensions.Configuration;

namespace WitnessBuild;

/// <summary>
/// Loads <see cref="Settings"/> from appsettings.json, environment-specific
/// overrides, and WITNESS_ environment variables.
/// </summary>
static class SettingsLoader
{
    public static Settings LoadFromEnv(bool enforceRequired = true)
    {
        var env = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";

        var config = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddJsonFile($"appsettings.{env}.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables("WITNESS_")
            .Build();

        string? C(string configPath, bool req = false)
        {
            var v = config[configPath];
            if (req && enforceRequired && string.IsNullOrWhiteSpace(v))
                throw new InvalidOperationException($"Missing required config: '{configPath}'");
            return string.IsNullOrWhiteSpace(v) ? null : v;
        }

        bool ParseBool(string configPath, bool defaultValue = false)
        {
            var raw = C(configPath);
            return raw is not null && bool.TryParse(raw, out var parsed) ? parsed : defaultValue;
        }

        var settings = new Settings
        {
            JenkinsUrl = (C("Jenkins:Url", true) ?? "").TrimEnd('/'),
            JenkinsUser = C("Jenkins:User", true) ?? "",
            JenkinsToken = C("Jenkins:ApiToken", true) ?? "",
            JobPath = C("Jenkins:Job", true) ?? "",
            JobBranch = C("Jenkins:JobBranch") ?? ExtractBranchFromJobPath(C("Jenkins:Job", true) ?? ""),
            ServiceBranch = C("Jenkins:ServiceBranch") ?? "",
            ServiceOverrides = C("Jenkins:ServiceOverrides") ?? "",
            JobParameters = config.GetSection("Jenkins:Parameters").GetChildren()
                .Where(p => p.Value is not null)
                .ToDictionary(p => p.Key, p => p.Value!, StringComparer.Ordinal),
            SysdevBase = C("SysdevDir") ?? Path.Combine(Environment.CurrentDirectory, "sysdev"),
            WitnessTitle = C("WitnessTitle") ?? $"Witness � {DateTime.Now:yyyy-MM-dd HH:mm}",
            BuildTimeoutSeconds = int.TryParse(C("Jenkins:BuildTimeoutSeconds"), out var t) ? t : 7200,
            DeleteFailedBuilds = ParseBool("Jenkins:DeleteFailedBuilds", defaultValue: true),

            FfmpegFallback = ParseBool("FfmpegFallback", defaultValue: true),
            RecordingDelayMs = int.TryParse(C("Timings:RecordingDelayMs") ?? C("RecordingDelayMs"), out var rd) ? rd : 3000,

            Slide1Title = C("Slides:Slide1Title") ?? "",
            Slide1Subtitle = C("Slides:Slide1Subtitle") ?? "Run: {RunId}",
            Slide2Title = C("Slides:Slide2Title") ?? "Build #{BuildNumber} In Progress�",
            Slide2Subtitle = C("Slides:Slide2Subtitle") ?? "Job: {JobPath}\nBuild: #{BuildNumber}\nStarted: {Timestamp}\n{BuildUrl}",
            Slide3Title = C("Slides:Slide3Title") ?? "Thank You",
            Slide3Subtitle = C("Slides:Slide3Subtitle") ?? "Build #{BuildNumber} � {Result}\nDuration: {Duration}\n{Timestamp}",

            SshPath = C("Ssh:Path") ?? "ssh",
            ScpPath = C("Ssh:ScpPath") ?? "scp",

            LinuxHost = C("Linux:Host"),
            LinuxUser = C("Linux:User"),
            LinuxKeyPath = C("Linux:KeyPath") ?? DetectDefaultSshKey(),
            LinuxDestDir = C("Linux:DestDir"),
            ReleasedArtifacts = C("Linux:ReleasedArtifacts") ?? "",

            LinuxWorkDir = C("LinuxScript:WorkDir"),
            LinuxProductName = C("LinuxScript:ProductName"),
            LinuxPostCommands = C("LinuxScript:PostCommands"),
            LinuxHashExtensions = C("LinuxScript:HashExtensions") ?? "tar.gz,tgz",
            LinuxTypingDelayMs = int.TryParse(C("LinuxScript:TypingDelayMs"), out var td) ? td : 20,
            LinuxCommandPauseMs = int.TryParse(C("LinuxScript:CommandPauseMs"), out var cp) ? cp : 1000,
            LinuxPostExecPauseMs = int.TryParse(C("LinuxScript:PostExecPauseMs"), out var pe) ? pe : 2000,
            CustomScriptPath = C("LinuxScript:CustomScriptPath"),
            LinuxPushFolder = C("LinuxScript:PushFolder") ?? "",

            // AI / LLM
            AiProvider       = C("Ai:Provider") ?? "None",
            AiEndpoint       = C("Ai:Endpoint") ?? "http://localhost:11434",
            AiModel          = C("Ai:Model") ?? "phi3:medium",
            AiApiKey         = C("Ai:ApiKey") ?? "",
            AiAzureApiVersion = C("Ai:AzureApiVersion") ?? "2024-02-01",
            AiTimeoutSeconds = int.TryParse(C("Ai:TimeoutSeconds"), out var aiT) ? aiT : 60,
            AwsRegion    = C("Ai:AwsRegion") ?? "us-east-1",
            AwsAccessKey = C("Ai:AwsAccessKey") ?? "",
            AwsSecretKey = C("Ai:AwsSecretKey") ?? "",

            // Timing & Timeouts
            SshTimeoutSeconds = int.TryParse(C("Timings:SshTimeoutSeconds"), out var ssh) ? ssh : 120,
            ScpTimeoutSeconds = int.TryParse(C("Timings:ScpTimeoutSeconds"), out var scp) ? scp : 600,
            JenkinsHttpTimeoutSeconds = int.TryParse(C("Timings:JenkinsHttpTimeoutSeconds"), out var jh) ? jh : 30,
            JenkinsPollIntervalSeconds = int.TryParse(C("Timings:JenkinsPollIntervalSeconds"), out var jp) ? jp : 5,
            FfmpegFramerate = int.TryParse(C("Timings:FfmpegFramerate"), out var ff) ? ff : 15,
            FfmpegStopTimeoutSeconds = int.TryParse(C("Timings:FfmpegStopTimeoutSeconds"), out var fs) ? fs : 60,
            SlideHoldSeconds = int.TryParse(C("Timings:SlideHoldSeconds"), out var sh) ? sh : 5,

            // PPT Design
            PptFontFamily = C("PptDesign:FontFamily") ?? "Segoe UI",
            PptFontSize = int.TryParse(C("PptDesign:FontSize"), out var pfs) ? pfs : 36,
            PptAccentColor = C("PptDesign:AccentColor") ?? "#FFFFFF",
            PptBackgroundColor = C("PptDesign:BackgroundColor") ?? "#202030",
            PptTextColor = C("PptDesign:TextColor") ?? "#CCCCCC"
        };

        PrintLoadedSettings(settings);
        return settings;
    }

    private static void PrintLoadedSettings(Settings s)
    {
        Console.WriteLine("> Settings loaded:");
        Console.WriteLine($"   HasLinux         : {s.HasLinux}");
        Console.WriteLine($"   LinuxWorkDir     : {s.LinuxWorkDir ?? "(auto-discover)"}");
        Console.WriteLine($"   LinuxProductName : {s.LinuxProductName ?? "(auto-derive)"}");
        Console.WriteLine($"   HashExtensions   : {s.LinuxHashExtensions}");
        Console.WriteLine($"   PushFolder       : {s.LinuxPushFolder}");
        Console.WriteLine($"   CustomScript     : {s.CustomScriptPath ?? "(none)"}");
    }
    private static string? DetectDefaultSshKey()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidates = ["id_ed25519", "id_rsa", "id_ecdsa"];
        foreach (var name in candidates)
        {
            var path = Path.Combine(home, ".ssh", name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    /// <summary>
    /// Extracts the branch segment from a full job path for backwards compatibility.
    /// e.g., "ACERESTCore/ACEREST.UmbrellaChart/proto%2FVerify" -> "proto%2FVerify"
    /// </summary>
    private static string ExtractBranchFromJobPath(string jobPath)
    {
        if (string.IsNullOrWhiteSpace(jobPath)) return "";
        var segments = jobPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length > 0 ? segments[^1] : "";
    }
}