using System.Security.Cryptography;
using System.Text.Json;

namespace WitnessBuild.UI;

/// <summary>
/// Tracks papush artifact files and their generated witness scripts in a local JSON file.
/// Used to detect unchanged artifacts (skip regeneration) and persist witness scripts
/// across sessions so edited scripts survive re-opens.
/// </summary>
internal sealed class WitnessScriptTracker
{
    private readonly string _trackerPath;
    private TrackerData _data;

    public WitnessScriptTracker(string baseDir)
    {
        _trackerPath = Path.Combine(baseDir, "witness_scripts.json");
        _data = Load();
    }

    internal sealed class ScriptEntry
    {
        public string ArtifactFileName { get; set; } = "";
        public string ArtifactHash { get; set; } = "";
        public string DownloadedAt { get; set; } = "";
        public string JobPath { get; set; } = "";
        public string WitnessScriptPath { get; set; } = "";
        public string WitnessScriptContent { get; set; } = "";
        public string GeneratedAt { get; set; } = "";
        public List<string> DiscoveredServices { get; set; } = new();
    }

    internal sealed class TrackerData
    {
        public List<ScriptEntry> Scripts { get; set; } = new();
    }

    private TrackerData Load()
    {
        if (!File.Exists(_trackerPath))
            return new TrackerData();
        try
        {
            var json = File.ReadAllText(_trackerPath);
            return JsonSerializer.Deserialize<TrackerData>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new TrackerData();
        }
        catch { return new TrackerData(); }
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_trackerPath, json);
    }

    public static string ComputeFileHash(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        var hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash);
    }

    /// <summary>
    /// Finds a previously tracked entry whose artifact content matches
    /// <paramref name="artifactPath"/> by SHA-256 hash.
    /// </summary>
    public ScriptEntry? FindMatchingEntry(string artifactPath)
    {
        if (!File.Exists(artifactPath)) return null;
        var hash = ComputeFileHash(artifactPath);
        return _data.Scripts.FirstOrDefault(e => e.ArtifactHash == hash);
    }

    /// <summary>
    /// Returns <c>true</c> and the saved entry when the artifact is unchanged
    /// and a witness script was previously saved for it.
    /// </summary>
    public (bool hasMatch, ScriptEntry? entry) CheckForExistingWitnessScript(string artifactPath)
    {
        var entry = FindMatchingEntry(artifactPath);
        if (entry == null)
            return (false, null);

        if (!string.IsNullOrWhiteSpace(entry.WitnessScriptContent))
            return (true, entry);

        if (!string.IsNullOrWhiteSpace(entry.WitnessScriptPath) && File.Exists(entry.WitnessScriptPath))
        {
            entry.WitnessScriptContent = File.ReadAllText(entry.WitnessScriptPath);
            return (true, entry);
        }

        return (false, null);
    }

    /// <summary>
    /// Records (or updates) the tracker entry for the given artifact and witness script.
    /// </summary>
    public void TrackScript(string artifactPath, string jobPath,
        string witnessScriptPath, string witnessScriptContent,
        List<string>? services = null)
    {
        if (!File.Exists(artifactPath)) return;

        var hash = ComputeFileHash(artifactPath);

        // Remove any previous entry with the same hash
        _data.Scripts.RemoveAll(e => e.ArtifactHash == hash);

        _data.Scripts.Add(new ScriptEntry
        {
            ArtifactFileName = Path.GetFileName(artifactPath),
            ArtifactHash = hash,
            DownloadedAt = DateTime.UtcNow.ToString("o"),
            JobPath = jobPath,
            WitnessScriptPath = witnessScriptPath,
            WitnessScriptContent = witnessScriptContent,
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            DiscoveredServices = services ?? new()
        });

        Save();
    }

    /// <summary>All tracked entries.</summary>
    public List<ScriptEntry> GetAllEntries() => _data.Scripts;
}
