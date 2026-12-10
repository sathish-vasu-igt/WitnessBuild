using System.Text;
using System.Text.RegularExpressions;

namespace WitnessBuild.UI;

/// <summary>
/// Generates a bash witness script that auto-discovers services
/// under the push folder after a successful build, and validates
/// uploaded scripts.
/// </summary>
internal static partial class ScriptBuilder
{
    // ══════════════════════════════════════════════════════════════════════
    //  Parse makepapush.sh to extract push folder
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reads a downloaded .sh file and extracts the target push folder path.
    /// Looks for variable assignments (DEST=, PUSH_DIR=, etc.), mkdir, or cp/rsync targets.
    /// Handles cases where PUSHFOLDER is just a name (not a path) by scanning
    /// mkdir lines that reference it to find the actual parent directory.
    /// </summary>
    public static string? ParsePushFolderFromScript(string scriptPath)
    {
        if (!File.Exists(scriptPath))
            return null;

        var lines = File.ReadAllLines(scriptPath);
        string? expandedMatch = null;   // from $VAR expansion (high priority)
        string? heuristicMatch = null;  // from keyword heuristics (low priority)
        // Track variable names and their values for inline expansion
        var assignedVars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line))
                continue;

            // Capture any PUSHFOLDER/DEST/etc variable assignment with path value
            var varMatch = PushFolderVarRegex().Match(line);
            if (varMatch.Success)
            {
                var val = varMatch.Groups["path"].Value;
                // If value contains unexpanded $VAR, treat as heuristic only
                if (val.Contains('$'))
                    heuristicMatch = val;
                else
                    expandedMatch = val;
                continue;
            }

            // Also capture PUSHFOLDER=SomeName (no path prefix) — just a folder name
            var nameOnlyMatch = PushFolderNameOnlyRegex().Match(line);
            if (nameOnlyMatch.Success)
            {
                assignedVars[nameOnlyMatch.Groups["varname"].Value] = nameOnlyMatch.Groups["value"].Value;
                continue;
            }

            var mkdirMatch = MkdirPathRegex().Match(line);
            if (mkdirMatch.Success)
            {
                var path = mkdirMatch.Groups["path"].Value;
                // If path references a known variable like $PUSHFOLDER, expand it
                if (path.Contains('$'))
                {
                    foreach (var kv in assignedVars)
                    {
                        var varRef = $"${kv.Key}";
                        var varRefBraced = $"${{{kv.Key}}}";
                        var idx = path.IndexOf(varRef, StringComparison.Ordinal);
                        if (idx < 0) idx = path.IndexOf(varRefBraced, StringComparison.Ordinal);
                        if (idx >= 0)
                        {
                            var parentPath = idx > 0 ? path[..idx].TrimEnd('/') : "";
                            string fullPath;
                            if (!string.IsNullOrWhiteSpace(parentPath))
                                fullPath = parentPath + "/" + kv.Value;
                            else
                                fullPath = kv.Value;

                            if (fullPath.StartsWith("~/"))
                                fullPath = "/root/" + fullPath[2..];
                            // Keep the shortest expanded path (the root push folder)
                            if (expandedMatch is null || fullPath.Length < expandedMatch.Length)
                                expandedMatch = fullPath;
                        }
                    }
                }
                else if (expandedMatch is null &&
                         (path.Contains("make", StringComparison.OrdinalIgnoreCase) ||
                          path.Contains("installer", StringComparison.OrdinalIgnoreCase)))
                {
                    heuristicMatch = path;
                }
            }

            // Only use cp/mv heuristics if we don't have an expanded match
            if (expandedMatch is null)
            {
                var cpMatch = CopyTargetRegex().Match(line);
                if (cpMatch.Success)
                {
                    var path = cpMatch.Groups["path"].Value;
                    if (!path.Contains('$') &&
                        (path.Contains("make", StringComparison.OrdinalIgnoreCase) ||
                         path.Contains("installer", StringComparison.OrdinalIgnoreCase)))
                        heuristicMatch = path;
                }
            }
        }

        // Prefer expanded match over heuristic
        var bestMatch = expandedMatch ?? heuristicMatch;

        if (bestMatch is not null && Path.HasExtension(bestMatch))
            bestMatch = Path.GetDirectoryName(bestMatch)?.Replace('\\', '/');

        // Resolve ~ to /root for Linux paths
        if (bestMatch is not null && bestMatch.StartsWith("~/"))
            bestMatch = "/root/" + bestMatch[2..];
        // All scripts run as root — resolve relative paths to /root/
        if (bestMatch is not null && !bestMatch.StartsWith('/') && !bestMatch.StartsWith('$'))
            bestMatch = "/root/" + bestMatch;
        return bestMatch;
    }

    /// <summary>
    /// Extracts the variable assignment lines from a papush script (everything before
    /// the first action command like rm, mkdir, wget, cd, etc.), sends them to the
    /// Linux server via SSH, and echoes back any output-folder variables.
    /// This lets bash itself resolve all parameter expansions, conditionals, etc.
    /// </summary>
    public static async Task<List<string>> ResolveOutputFoldersViaSshAsync(
        Settings cfg, string scriptPath)
    {
        var folders = new List<string>();
        if (!File.Exists(scriptPath)) return folders;

        var lines = File.ReadAllLines(scriptPath);

        // Scan the ENTIRE script for variable assignments and conditionals.
        // We don't break early — papush scripts often have echo/cd/etc before
        // the key variable assignments like PUSHFOLDER, TMP_PAPUSH_CREATION_DIR.
        var varBlock = new System.Text.StringBuilder();
        // Track which output-var names we see assigned
        var outputVarNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PUSHFOLDER", "TMP_PAPUSH_CREATION_DIR", "DEST", "PUSH_DIR",
            "INSTALL_DIR", "DESTDIR", "TARGET_DIR", "BASE_DIR",
            "OUTPUT_DIR", "SAVE_DIR", "EXPORT_DIR"
        };
        var foundVars = new List<string>();

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            // Always keep shebang and comments
            if (line.StartsWith("#!")) { varBlock.AppendLine(line); continue; }
            if (line.StartsWith('#')) continue;

            // Include lines that contain variable assignments (VAR=value)
            // Also include if/then/else/fi/for/done for conditionals
            bool isAssignment = line.Contains('=') && !line.StartsWith("echo", StringComparison.OrdinalIgnoreCase);
            bool isConditional = line.StartsWith("if ", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("if[", StringComparison.OrdinalIgnoreCase)
                || line == "then" || line == "else" || line == "fi"
                || line.StartsWith("elif ", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("for ", StringComparison.OrdinalIgnoreCase)
                || line == "done" || line.StartsWith("case ", StringComparison.OrdinalIgnoreCase)
                || line == "esac" || line.StartsWith("function ", StringComparison.OrdinalIgnoreCase)
                || line == "{" || line == "}";
            bool isSourceOrExport = line.StartsWith("source ", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith(". ", StringComparison.Ordinal)
                || line.StartsWith("export ", StringComparison.OrdinalIgnoreCase);

            if (isAssignment || isConditional || isSourceOrExport)
                varBlock.AppendLine(rawLine);

            // Track which output vars are assigned
            foreach (var name in outputVarNames)
            {
                if (line.Contains(name + "=", StringComparison.Ordinal))
                    foundVars.Add(name);
            }
        }

        if (foundVars.Count == 0) return folders;

        // Append echo lines for each found output var
        foreach (var v in foundVars)
            varBlock.AppendLine($"echo \"OUTFOLDER:{v}=${v}\"");

        // Also scan ALL script lines for mkdir paths that reference tracked vars.
        // This resolves cases like PUSHFOLDER=SomeName + mkdir -p ~/parent/$PUSHFOLDER
        // where the variable alone is just a name, not a full path.
        var seenMkdirPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
            if (!line.StartsWith("mkdir", StringComparison.OrdinalIgnoreCase)) continue;

            // Check if any tracked var is referenced
            bool refsVar = foundVars.Any(v =>
                line.Contains($"${v}", StringComparison.Ordinal) ||
                line.Contains($"${{{v}}}", StringComparison.Ordinal));
            if (!refsVar) continue;

            // Extract the path argument from mkdir -p <path>
            var mkMatch = Regex.Match(line, @"mkdir\s+(?:-p\s+)?[""']?(~?/?[^\s""']+)");
            if (mkMatch.Success)
            {
                var mkPath = mkMatch.Groups[1].Value;
                // Use $HOME instead of ~ so bash expands it properly
                mkPath = mkPath.Replace("~", "$HOME");
                if (seenMkdirPaths.Add(mkPath))
                    varBlock.AppendLine($"echo \"OUTFOLDER:MKDIR={mkPath}\"");
            }
        }

        // Send to Linux via SSH and let bash resolve everything
        var script = varBlock.ToString().Replace("\r\n", "\n");
        var escaped = script.Replace("'", "'\\''");
        var (code, stdout, _) = await SshHelper.RunSshAsync(cfg, $"bash -c '{escaped}'");
        if (code != 0 || string.IsNullOrWhiteSpace(stdout)) return folders;

        // Parse echoed paths
        foreach (var outLine in stdout.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (!outLine.StartsWith("OUTFOLDER:")) continue;
            var eqIdx = outLine.IndexOf('=');
            if (eqIdx < 0) continue;
            var path = outLine[(eqIdx + 1)..].Trim();
            // Resolve ~/
            if (path.StartsWith("~/")) path = "/root/" + path[2..];
            // Relative paths are under /root/ (all scripts run as root)
            if (!string.IsNullOrWhiteSpace(path) && !path.StartsWith('/') && !path.StartsWith('$'))
                path = "/root/" + path;
            if (!string.IsNullOrWhiteSpace(path) && path.StartsWith('/') && !folders.Contains(path))
                folders.Add(path);
        }

        // Sort by path length (longest first) so the most specific path is tried first
        // e.g. /root/floornet-marker-service-installer/FloorNet_Marker_Service_2.0 before /root/FloorNet_Marker_Service_2.0
        folders.Sort((a, b) => b.Length.CompareTo(a.Length));

        return folders;
    }

    [GeneratedRegex(@"^\s*(?:DEST|PUSH_DIR|INSTALL_DIR|DESTDIR|TARGET_DIR|BASE_DIR|OUTPUT_DIR|SAVE_DIR|EXPORT_DIR|PUSHFOLDER|TMP_PAPUSH_CREATION_DIR)\s*=\s*[""']?(?<path>[~/\$][^""'\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex PushFolderVarRegex();

    // Matches PUSHFOLDER=SomeName where value is NOT a path (no / or ~ prefix)
    [GeneratedRegex(@"^\s*(?<varname>DEST|PUSH_DIR|INSTALL_DIR|DESTDIR|TARGET_DIR|BASE_DIR|OUTPUT_DIR|SAVE_DIR|EXPORT_DIR|PUSHFOLDER|TMP_PAPUSH_CREATION_DIR)\s*=\s*[""']?(?<value>[A-Za-z0-9_][A-Za-z0-9_.+-]*)[""']?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex PushFolderNameOnlyRegex();

    [GeneratedRegex(@"mkdir\s+(?:-p\s+)?[""']?(?<path>[~/\$A-Za-z][^""'\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex MkdirPathRegex();

    [GeneratedRegex(@"(?:cp|rsync|mv)\s+.*\s+[""']?(?<path>[~/\$A-Za-z][^""'\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CopyTargetRegex();

    /// <summary>
    /// Parses a papush .sh script to extract which SERVICE_NAME and SERVICE_FOLDERNAME
    /// entries it creates. Returns the list of service folder names (e.g. ACEREST_Service).
    /// Also includes INSTALLER_PARENT_FOLDER and BOM folder names if present.
    /// </summary>
    public static List<string> ParseServiceFoldersFromScript(string scriptPath)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(scriptPath)) return folders.ToList();

        var lines = File.ReadAllLines(scriptPath);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;

            // SERVICE_FOLDERNAME+=(ACEREST_BucketsBalances_Service)
            var folderMatch = Regex.Match(line, @"SERVICE_FOLDERNAME\+?=\s*\(?([^)]+)\)?");
            if (folderMatch.Success)
            {
                var val = folderMatch.Groups[1].Value.Trim().Trim('"', '\'', '(', ')');
                if (!string.IsNullOrWhiteSpace(val) && !val.StartsWith('$'))
                    folders.Add(val);
            }

            // INSTALLER_PARENT_FOLDER=ACEREST_Installer
            var installerMatch = Regex.Match(line, @"INSTALLER_PARENT_FOLDER\s*=\s*[""']?([A-Za-z0-9_]+)");
            if (installerMatch.Success)
                folders.Add(installerMatch.Groups[1].Value);

            // BOM_NAME=ACEREST_BOM/470006084_...  → extract "ACEREST_BOM"
            var bomMatch = Regex.Match(line, @"BOM_NAME\s*=\s*[""']?([A-Za-z0-9_]+)/");
            if (bomMatch.Success)
                folders.Add(bomMatch.Groups[1].Value);
        }

        // For single-service scripts (no SERVICE_FOLDERNAME array), try SERVICE_NAME
        if (folders.Count == 0)
        {
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;

                // SERVICE_NAME="470005948_ACEREST_SVC_2.4.1" — this is a version name, not a folder
                // But the folder is typically the parent folder containing this version
                // For single-service scripts, the folder name matches the push folder structure
                var singleMatch = Regex.Match(line, @"^SERVICE_NAME\s*=\s*[""']?(\d+_[A-Za-z0-9_.]+)");
                if (singleMatch.Success)
                {
                    // Store the version folder name so we can match by version
                    folders.Add("__VERSION__:" + singleMatch.Groups[1].Value);
                }
            }
        }

        return folders.ToList();
    }

    /// <summary>Result of comparing declared script folders with discovered server folders.</summary>
    internal sealed record ServiceComparisonResult(
        List<DiscoveredService> Matched,
        List<string> DeclaredButNotFound,
        List<DiscoveredService> FoundButNotDeclared);

    /// <summary>
    /// Filters discovered services to only those belonging to the given artifact script.
    /// If the script declares SERVICE_FOLDERNAME entries, filters by folder name.
    /// If no match info available, returns all services (backward compatible).
    /// </summary>
    public static List<DiscoveredService> FilterServicesByArtifact(
        List<DiscoveredService> allServices, string artifactScriptPath)
    {
        return CompareServicesByArtifact(allServices, artifactScriptPath).Matched;
    }

    /// <summary>
    /// Compares declared service folders in the .sh script with discovered folders on the server.
    /// Returns matched services, declared-but-not-found names, and found-but-not-declared services.
    /// </summary>
    public static ServiceComparisonResult CompareServicesByArtifact(
        List<DiscoveredService> allServices, string artifactScriptPath)
    {
        var declared = ParseServiceFoldersFromScript(artifactScriptPath);
        if (declared.Count == 0)
            return new(allServices, [], []);

        // Separate version-based matches from folder-based matches
        var versionNames = declared.Where(d => d.StartsWith("__VERSION__:"))
            .Select(d => d["__VERSION__:".Length..]).ToList();
        var folderNames = declared.Where(d => !d.StartsWith("__VERSION__:")).ToList();

        if (folderNames.Count > 0)
        {
            var matched = allServices.Where(s =>
                folderNames.Any(f => s.ServiceFolder.Equals(f, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            var matchedFolders = matched.Select(s => s.ServiceFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var notFound = folderNames.Where(f => !matchedFolders.Contains(f)).ToList();
            var extra = allServices.Where(s => !matchedFolders.Contains(s.ServiceFolder)).ToList();
            return new(matched, notFound, extra);
        }

        if (versionNames.Count > 0)
        {
            var matched = allServices.Where(s =>
                versionNames.Any(v => s.VersionFolder.Equals(v, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            var matchedVersions = matched.Select(s => s.VersionFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var notFound = versionNames.Where(v => !matchedVersions.Contains(v)).ToList();
            var extra = allServices.Where(s => !matchedVersions.Contains(s.VersionFolder)).ToList();

            // Single-service installer-type papush only declares one SERVICE_NAME but
            // typically produces sibling Installer / BOM / Iso dirs. We must include those
            // siblings so their .tar.gz / .iso get sha1summed into a WitnessBuild folder.
            // Promote any "extra" sibling whose path is under the same parent directory
            // as a matched service into the matched set.
            if (matched.Count > 0)
            {
                var matchedParents = matched
                    .Select(s => GetParentPath(s.FullPath))
                    .Where(p => !string.IsNullOrEmpty(p))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var promoted = extra
                    .Where(s => matchedParents.Contains(GetParentPath(s.FullPath)))
                    .ToList();
                if (promoted.Count > 0)
                {
                    matched.AddRange(promoted);
                    extra = extra.Except(promoted).ToList();
                }
            }

            return new(matched, notFound, extra);
        }

        return new(allServices, [], []);
    }

    private static string GetParentPath(string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath)) return "";
        var trimmed = fullPath.TrimEnd('/');
        var idx = trimmed.LastIndexOf('/');
        return idx > 0 ? trimmed[..idx] : "";
    }

    /// <summary>
    /// Escapes a string for safe inclusion inside single-quoted bash arguments.
    /// </summary>
    private static string EscapeBashString(string s) =>
        string.IsNullOrEmpty(s) ? "" : s.Replace("'", "'\\''");

    // ══════════════════════════════════════════════════════════════════════
    //  Remote discovery
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// A folder that directly contains hashable archive files. The witness script
    /// will `cd` into this folder, sha1sum each file, and write the digest to
    /// `../WitnessBuild/&lt;file&gt;.sha1`.
    /// </summary>
    internal sealed record FileBucket(string DirName, List<string> Files);

    /// <summary>
    /// A discovered version directory containing one or more buckets of archive files.
    /// FullPath is the parent directory of every bucket; sha1 outputs go to
    /// FullPath/WitnessBuild/.
    /// </summary>
    internal sealed record DiscoveredService(
        string ServiceFolder,
        string VersionFolder,
        string FullPath,
        List<FileBucket> Buckets,
        bool HasWitnessBuild
    )
    {
        // ── Backward-compatible projections (do not hard-code names) ──
        // These pick the "first" image-like and source-like buckets out of the
        // discovered list so old code paths still see something sensible. They
        // are never used to drive the actual witness commands.
        public List<string> ImageFiles =>
            (Buckets.FirstOrDefault(b =>
                b.DirName.Contains("image", StringComparison.OrdinalIgnoreCase) ||
                b.DirName.Contains("iso", StringComparison.OrdinalIgnoreCase))
             ?? Buckets.FirstOrDefault())?.Files ?? new();

        public List<string> SrcFiles =>
            (Buckets.FirstOrDefault(b =>
                b.DirName.Equals("src", StringComparison.OrdinalIgnoreCase) ||
                b.DirName.Contains("source", StringComparison.OrdinalIgnoreCase)))?.Files ?? new();

        public string ImageDirName =>
            (Buckets.FirstOrDefault(b =>
                b.DirName.Contains("image", StringComparison.OrdinalIgnoreCase) ||
                b.DirName.Contains("iso", StringComparison.OrdinalIgnoreCase))
             ?? Buckets.FirstOrDefault())?.DirName ?? "Image";
    }

    /// <summary>
    /// SSHs into the Linux box and discovers every directory under <paramref name="pushFolder"/>
    /// that directly contains hashable archive files. Folder names are NOT hard-coded —
    /// any directory holding `*.tar.gz`, `*.tgz`, `*.iso`, `*.zip`, `*.rpm`, `*.deb`, etc.
    /// becomes a bucket. Buckets sharing a parent directory are grouped into one
    /// <see cref="DiscoveredService"/>.
    /// </summary>
    public static async Task<List<DiscoveredService>> DiscoverRemoteServicesAsync(
        Settings cfg, string pushFolder)
    {
        var services = new List<DiscoveredService>();
        if (string.IsNullOrWhiteSpace(pushFolder)) return services;

        // Hashable file extensions — configurable via Settings.LinuxHashExtensions.
        // These are the file types we treat as build artefacts worth witnessing.
        var exts = (cfg.LinuxHashExtensions ?? "tar.gz,tgz")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Trim().TrimStart('.').ToLowerInvariant())
            .Where(e => e.Length > 0)
            .Distinct()
            .ToList();
        // Always include common archive/installer types so generic papush layouts work.
        foreach (var defaultExt in new[] { "tar.gz", "tgz", "tar", "iso", "zip", "rpm", "deb" })
            if (!exts.Contains(defaultExt)) exts.Add(defaultExt);

        // Build a single bash `find` that prints every archive file's full path.
        // -path '*/WitnessBuild/*' is excluded so we don't witness our own digests.
        var nameClauses = string.Join(" -o ", exts.Select(e => $"-name '*.{e}'"));
        var findCmd =
            $"find '{EscapeBashString(pushFolder)}' -type f \\( {nameClauses} \\) " +
            $"-not -path '*/WitnessBuild/*' 2>/dev/null | sort";

        var (code, stdout, _) = await SshHelper.RunSshAsync(cfg, findCmd);
        if (code != 0 || string.IsNullOrWhiteSpace(stdout)) return services;

        // Group files by their immediate parent directory (the "bucket").
        var bucketByDir = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var slash = line.LastIndexOf('/');
            if (slash <= 0) continue;
            var dir = line[..slash];
            var file = line[(slash + 1)..];
            if (!bucketByDir.TryGetValue(dir, out var list))
                bucketByDir[dir] = list = new List<string>();
            list.Add(file);
        }

        // Group buckets by their parent directory (the "version" dir).
        var byVersionDir = bucketByDir
            .GroupBy(kv => GetParentPath(kv.Key))
            .Where(g => !string.IsNullOrEmpty(g.Key));

        // Probe each version dir once for an existing WitnessBuild/ folder.
        var versionDirs = byVersionDir.Select(g => g.Key).Distinct().ToList();
        var hasWb = new HashSet<string>(StringComparer.Ordinal);
        if (versionDirs.Count > 0)
        {
            var probe = string.Join(" ", versionDirs.Select(d =>
                $"[ -d '{EscapeBashString(d)}/WitnessBuild' ] && echo '{EscapeBashString(d)}';"));
            var (pc, pOut, _) = await SshHelper.RunSshAsync(cfg, probe);
            if (pc == 0 && !string.IsNullOrWhiteSpace(pOut))
                foreach (var d in pOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    hasWb.Add(d);
        }

        foreach (var grp in byVersionDir.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var versionPath = grp.Key;
            var versionFolder = Path.GetFileName(versionPath.TrimEnd('/'));
            var serviceFolder = Path.GetFileName(GetParentPath(versionPath).TrimEnd('/'));

            var buckets = grp
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new FileBucket(
                    DirName: Path.GetFileName(kv.Key.TrimEnd('/')),
                    Files: kv.Value.OrderBy(f => f, StringComparer.Ordinal).ToList()))
                .ToList();

            services.Add(new DiscoveredService(
                ServiceFolder: serviceFolder,
                VersionFolder: versionFolder,
                FullPath: versionPath,
                Buckets: buckets,
                HasWitnessBuild: hasWb.Contains(versionPath)));
        }

        return services;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Generate discovered script
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Generates a step-by-step bash script based on discovered services
    /// with exact cd/ls/sha1sum/cat commands — flat, no loops, human-readable
    /// for regulatory/witness evidence and screen recording.
    /// </summary>
    public static string GenerateDiscoveredScript(
        string pushFolder,
        List<DiscoveredService> services,
        string? consoleUrl = null,
        string? productName = null,
        string? artifactUrl = null,
        string? artifactFileName = null)
    {
        var sb = new StringBuilder();

        sb.AppendLine("#!/usr/bin/env bash");
        sb.AppendLine("# ════════════════════════════════════════════════════════");
        sb.AppendLine("# Witness Build — Auto-Discovered Script");
        sb.AppendLine($"# Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"# Push Folder: {pushFolder}");
        sb.AppendLine($"# Services discovered: {services.Count}");
        if (!string.IsNullOrWhiteSpace(artifactFileName))
            sb.AppendLine($"# Artifact: {artifactFileName}");
        sb.AppendLine("# ════════════════════════════════════════════════════════");
        sb.AppendLine();

        // ── Phase 1: Record what was done (papush already executed in terminal 1) ──
        if (!string.IsNullOrWhiteSpace(artifactUrl) && !string.IsNullOrWhiteSpace(artifactFileName))
        {
            sb.AppendLine($"# ── PaPush Script: {artifactFileName} (already executed) ──");
            sb.AppendLine("# cd /root/");
            sb.AppendLine($"# wget {artifactUrl} -O {artifactFileName}");
            sb.AppendLine($"# chmod 777 {artifactFileName}");
            sb.AppendLine($"# ./{artifactFileName}");
            sb.AppendLine();
        }

        // ── Phase 2: Navigate to push folder root ──
        var pushParent = pushFolder.TrimEnd('/');
        var lastSlash = pushParent.LastIndexOf('/');
        if (lastSlash > 0)
        {
            var parentDir = pushParent[..lastSlash];
            sb.AppendLine($"cd {parentDir}");
            sb.AppendLine("ls");
        }
        sb.AppendLine($"cd {pushFolder}");
        sb.AppendLine("ls");
        sb.AppendLine();

        // Pick a folder for the build log: the BOM (bill of materials) package when the
        // papush produces one; otherwise one whose name suggests a service and that has at
        // least one bucket; otherwise the first service with buckets; otherwise the first.
        var buildLogService = services.FirstOrDefault(s =>
            s.Buckets.Count > 0 &&
            (s.ServiceFolder.Contains("BOM", StringComparison.OrdinalIgnoreCase) ||
             s.VersionFolder.Contains("BOM", StringComparison.OrdinalIgnoreCase)))
            ?? services.FirstOrDefault(s =>
            s.Buckets.Count > 0 &&
            s.ServiceFolder.Contains("Service", StringComparison.OrdinalIgnoreCase))
            ?? services.FirstOrDefault(s => s.Buckets.Count > 0)
            ?? services.FirstOrDefault();

        // ── Phase 3: For each service — create WitnessBuild, sha1 every bucket ──
        int svcNum = 0;
        foreach (var svc in services)
        {
            svcNum++;
            var label = string.IsNullOrEmpty(svc.ServiceFolder) ? svc.VersionFolder : svc.ServiceFolder;
            sb.AppendLine($"# ── Service {svcNum}/{services.Count}: {label} ──");
            sb.AppendLine($"cd '{svc.FullPath}'/");
            sb.AppendLine("ls");
            sb.AppendLine("mkdir -p WitnessBuild");

            foreach (var bucket in svc.Buckets)
            {
                if (bucket.Files.Count == 0) continue;
                sb.AppendLine($"cd '{bucket.DirName}'/");
                sb.AppendLine("ls");
                foreach (var file in bucket.Files)
                    sb.AppendLine($"sha1sum '{file}' > '../WitnessBuild/{file}.sha1'");
                sb.AppendLine("cd ..");
            }

            sb.AppendLine();
        }

        // ── Phase 4: Download Jenkins console log into first service's WitnessBuild ──
        if (!string.IsNullOrWhiteSpace(consoleUrl) && buildLogService is not null)
        {
            var logName = !string.IsNullOrWhiteSpace(productName)
                ? $"{productName}_build.log"
                : "build.log";

            sb.AppendLine($"# ── Jenkins Build Log ──");
            sb.AppendLine($"cd '{buildLogService.FullPath}/WitnessBuild/'");
            sb.AppendLine("ls");
            sb.AppendLine($"wget '{consoleUrl}'");
            sb.AppendLine("ls");
            sb.AppendLine($"mv console {logName}");
            sb.AppendLine($"sha1sum {logName} > {logName}.sha1");
            sb.AppendLine("ls");
            sb.AppendLine();
        }

        // ── Phase 5: Display all SHA1 checksums for verification ──
        sb.AppendLine("# ── Verify SHA1 checksums ──");
        foreach (var svc in services)
        {
            if (svc.Buckets.Sum(b => b.Files.Count) == 0) continue;
            sb.AppendLine($"cd '{svc.FullPath}/WitnessBuild/'");
            sb.AppendLine("ls");
            foreach (var bucket in svc.Buckets)
                foreach (var file in bucket.Files)
                    sb.AppendLine($"cat '{file}.sha1'");
            if (svc == buildLogService && !string.IsNullOrWhiteSpace(consoleUrl))
            {
                var logName = !string.IsNullOrWhiteSpace(productName) ? $"{productName}_build.log" : "build.log";
                sb.AppendLine($"cat {logName}.sha1");
            }
            sb.AppendLine();
        }

        sb.AppendLine("# ── Done ──");

        return sb.ToString();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Auto-discovery script (generic)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Generates a generic discovery-based bash script that walks the push folder.
    /// </summary>
    public static string GenerateAutoDiscoveryScript(
        string pushFolder,
        string hashCmd = "sha1sum",
        int buildNumber = 0,
        string? artifactFileName = null,
        string? buildUrl = null)
    {
        if (string.IsNullOrWhiteSpace(pushFolder))
            pushFolder = "$HOME";
        if (string.IsNullOrWhiteSpace(hashCmd))
            hashCmd = "sha1sum";

        var sb = new StringBuilder();
        sb.AppendLine("#!/bin/bash");
        sb.AppendLine("set -e");
        sb.AppendLine();
        sb.AppendLine($"PUSHFOLDER=\"{pushFolder}\"");
        sb.AppendLine($"HASH_CMD=\"{hashCmd}\"");
        sb.AppendLine();
        sb.AppendLine("FOUND=0");
        sb.AppendLine("for SERVICE_FOLDER in \"$PUSHFOLDER\"/*/; do");
        sb.AppendLine("  [ -d \"$SERVICE_FOLDER\" ] || continue");
        sb.AppendLine("  for VERSION_DIR in \"$SERVICE_FOLDER\"*/; do");
        sb.AppendLine("    [ -d \"$VERSION_DIR\" ] || continue");
        sb.AppendLine("    mkdir -p \"$VERSION_DIR/WitnessBuild\"");
        sb.AppendLine("    # Handle Image/ or *_Image/ folder");
        sb.AppendLine("    IMG_DIR=$(find \"$VERSION_DIR\" -maxdepth 1 -type d \\( -name 'Image' -o -name '*_Image' \\) | head -1)");
        sb.AppendLine("    if [ -n \"$IMG_DIR\" ]; then");
        sb.AppendLine("      for TAR in \"$IMG_DIR\"/*.tar.gz \"$IMG_DIR\"/*.iso; do");
        sb.AppendLine("        [ -f \"$TAR\" ] && $HASH_CMD \"$TAR\" > \"$VERSION_DIR/WitnessBuild/$(basename \"$TAR\").sha1\"");
        sb.AppendLine("      done");
        sb.AppendLine("    fi");
        sb.AppendLine("    if [ -d \"$VERSION_DIR/Src\" ]; then");
        sb.AppendLine("      for SRC in \"$VERSION_DIR/Src\"/*.tgz \"$VERSION_DIR/Src\"/*.tar.gz; do");
        sb.AppendLine("        [ -f \"$SRC\" ] && $HASH_CMD \"$SRC\" > \"$VERSION_DIR/WitnessBuild/$(basename \"$SRC\").sha1\"");
        sb.AppendLine("      done");
        sb.AppendLine("    fi");
        sb.AppendLine("    FOUND=$((FOUND + 1))");
        sb.AppendLine("  done");
        sb.AppendLine("done");
        sb.AppendLine("echo \"Done — $FOUND service(s) processed\"");

        return sb.ToString();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Script validation
    // ══════════════════════════════════════════════════════════════════════

    public static List<string> ValidateScript(string filePath)
    {
        var issues = new List<string>();
        if (!File.Exists(filePath)) { issues.Add("File not found."); return issues; }
        if (!filePath.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
            issues.Add("File does not have a .sh extension.");

        var lines = File.ReadAllLines(filePath);
        if (lines.Length == 0) { issues.Add("Script file is empty."); return issues; }
        if (!lines[0].TrimStart().StartsWith("#!"))
            issues.Add("Missing shebang line (e.g. #!/bin/bash).");

        var executableLines = lines
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith('#'))
            .ToList();
        if (executableLines.Count == 0)
            issues.Add("No executable commands found.");

        string[] dangerous = ["rm -rf /", "mkfs", "> /dev/sd", "dd if="];
        foreach (var line in executableLines)
            foreach (var pattern in dangerous)
                if (line.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                    issues.Add($"Potentially dangerous command: '{line.Trim()}'");

        return issues;
    }
}