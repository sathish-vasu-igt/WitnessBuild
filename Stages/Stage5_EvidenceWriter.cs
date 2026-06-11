using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WitnessBuild.Stages;

/// <summary>
/// Stage 5: Write the evidence manifest (hashes + manifest.json) after all stages complete.
/// </summary>
internal sealed class EvidenceWriter
{
    private readonly Settings _cfg;

    public EvidenceWriter(Settings cfg)
    {
        _cfg = cfg;
    }

    /// <summary>
    /// Computes file hashes and writes the final <c>manifest.json</c>.
    /// Accepts a nullable build result so evidence is still written
    /// even when the Jenkins build stage was skipped.
    /// </summary>
    public void Write(JenkinsBuildRunner.BuildResult? build)
    {
        Evidence.WriteHashes(_cfg);

        var manifest = new
        {
            _cfg.RunId,
            _cfg.JobPath,
            BuildNumber = build?.BuildNumber ?? 0,
            Result = build?.Result ?? "N/A",
            startedUtc = build?.BuildStart ?? DateTimeOffset.UtcNow,
            finishedUtc = DateTimeOffset.UtcNow,
            durationSeconds = build?.BuildDuration.TotalSeconds ?? 0,
            ppt = _cfg.PptPath
        };

        File.WriteAllText(
            Path.Combine(_cfg.RunDir, "manifest.json"),
            JsonSerializer.Serialize(manifest, JsonOptions()));

        Console.WriteLine($"> ✔ Evidence manifest written: {Path.Combine(_cfg.RunDir, "manifest.json")}");
    }

    private static JsonSerializerOptions JsonOptions() => new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}