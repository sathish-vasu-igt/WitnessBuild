using System.Diagnostics;
using System.Text;
using WitnessBuild;

/// <summary>
/// Copies a local artifact (make-papush*.sh) to the remote Linux build folder and executes it.
/// Then collects all WitnessBuild evidence back to the local run directory.
/// Uses configurable settings instead of hardcoded product names.
/// </summary>
static class LinuxPostBuild
{
    /// <summary>
    /// Verifies all prerequisites before running the post-build on Linux.
    /// Returns true if all checks pass.
    /// </summary>
    public static async Task<bool> VerifyPrerequisitesAsync(Settings cfg, string? localArtifactPath = null)
    {
        Console.WriteLine("> LinuxPostBuild: Running pre-flight checks...");

        if (!cfg.HasLinux)
        {
            Console.WriteLine("✖ Linux host/user/key/dest not fully configured.");
            return false;
        }

        if (!File.Exists(cfg.LinuxKeyPath))
        {
            Console.WriteLine($"✖ SSH key not found: {cfg.LinuxKeyPath}");
            return false;
        }

        Console.WriteLine($"> Verifying SSH connectivity to {cfg.LinuxUser}@{cfg.LinuxHost}...");
        var connected = await SshKeySetup.VerifyConnectionAsync(
            cfg.LinuxHost!, cfg.LinuxUser!, cfg.LinuxKeyPath!);

        if (!connected)
        {
            Console.WriteLine($"✖ Cannot connect to {cfg.LinuxUser}@{cfg.LinuxHost} via SSH.");
            return false;
        }
        Console.WriteLine("> ✔ SSH connection verified.");

        if (!string.IsNullOrWhiteSpace(localArtifactPath) && !File.Exists(localArtifactPath))
        {
            Console.WriteLine($"✖ Local artifact not found: {localArtifactPath}");
            return false;
        }

        if (string.IsNullOrWhiteSpace(localArtifactPath))
        {
            Console.WriteLine("> No local artifact — verifying Jenkins lastSuccessfulBuild...");
            try
            {
                var jenkins = new JenkinsClient(cfg);
                var (ok, status) = await jenkins.VerifyAccessAsync();
                if (!ok)
                {
                    Console.WriteLine($"✖ Jenkins not reachable (HTTP {(int)status}).");
                    return false;
                }
                Console.WriteLine("> ✔ Jenkins is reachable.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✖ Jenkins verification failed: {ex.Message}");
                return false;
            }
        }

        Console.WriteLine($"> Checking remote directory: {cfg.LinuxDestDir}");
        var (mkCode, _, mkErr) = await SshHelper.RunSshAsync(cfg,
            $"mkdir -p '{cfg.LinuxDestDir!.TrimEnd('/')}' && echo WRITABLE");

        if (mkCode != 0)
        {
            Console.WriteLine($"✖ Cannot create remote directory: {mkErr.Trim()}");
            return false;
        }
        Console.WriteLine("> ✔ Remote destination directory is writable.");

        var remoteRunDir = $"{cfg.LinuxDestDir!.TrimEnd('/')}/{cfg.RunId}";
        var (chkCode, chkOut, _) = await SshHelper.RunSshAsync(cfg,
            $"test -d '{remoteRunDir}' && echo EXISTS || echo NOTFOUND");

        if (chkOut.Trim().Contains("EXISTS"))
        {
            Console.WriteLine($"> [warn] Remote run folder already exists: {remoteRunDir}");
            Console.WriteLine(">        It will be reused. Old files may be overwritten.");
        }

        Console.WriteLine("> ✔ All LinuxPostBuild pre-flight checks passed.");
        return true;
    }

    /// <summary>
    /// Copies a local artifact (make-papush*.sh) to the remote Linux build folder and executes it.
    /// Then collects all WitnessBuild evidence back to the local run directory.
    /// </summary>
    /// <param name="cfg">Application settings.</param>
    /// <param name="localArtifactPath">
    /// Local path to the make-papush*.sh file downloaded from Jenkins artifacts.
    /// If null, the method falls back to downloading from Jenkins lastSuccessfulBuild.
    /// </param>
    public static async Task RunExternalEventsLastSuccessfulAsync(Settings cfg, string? localArtifactPath = null)
    {
        if (!await VerifyPrerequisitesAsync(cfg, localArtifactPath))
        {
            throw new InvalidOperationException(
                "LinuxPostBuild pre-flight checks failed. See console output for details.");
        }

        var remoteRunDir = $"{cfg.LinuxDestDir!.TrimEnd('/')}/{cfg.RunId}";
        var remoteWork = $"{remoteRunDir}/work";
        var remoteEvidence = $"{remoteRunDir}/witness";
        var remoteScript = $"{remoteRunDir}/run_last_success.sh";

        // Ensure remote directories exist
        Console.WriteLine($"> Preparing remote directories under: {remoteRunDir}");
        await SshHelper.RunSshAsync(cfg,
            $"mkdir -p '{remoteRunDir}' '{remoteEvidence}' '{remoteWork}' '{remoteRunDir}/artifacts'");

        // Determine the make-papush script
        string remoteArtifactPath;
        string artifactFileName;
        if (!string.IsNullOrWhiteSpace(localArtifactPath) && File.Exists(localArtifactPath))
        {
            artifactFileName = Path.GetFileName(localArtifactPath);
            remoteArtifactPath = $"{remoteRunDir}/artifacts/{artifactFileName}";

            Console.WriteLine($"> SCP artifact → {cfg.LinuxUser}@{cfg.LinuxHost}:{remoteArtifactPath}");
            var (scpCode, _, scpErr) = await SshHelper.RunScpAsync(cfg, localArtifactPath, remoteArtifactPath);
            if (scpCode != 0)
                throw new InvalidOperationException($"SCP failed (exit {scpCode}): {scpErr.Trim()}");

            Console.WriteLine($"> ✔ Artifact copied to Linux: {remoteArtifactPath}");
        }
        else
        {
            // Fallback: download from Jenkins lastSuccessfulBuild directly on Linux
            var jobBase = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, cfg.JobPath);

            // Find the actual make-*papush*.sh artifact name from Jenkins API
            artifactFileName = await FindMakePapushArtifactNameAsync(cfg) ?? "make-papush.sh";
            var toolsUrl = $"{jobBase}/lastSuccessfulBuild/artifact/tools/{artifactFileName}";
            remoteArtifactPath = $"{remoteWork}/{artifactFileName}";

            Console.WriteLine($"> Downloading artifact on Linux from: {toolsUrl}");
            var (wgetCode, _, wgetErr) = await SshHelper.RunSshAsync(cfg,
                $"wget -q '{Esc(toolsUrl)}' -O '{Esc(remoteArtifactPath)}'");
            if (wgetCode != 0)
                throw new InvalidOperationException($"wget failed (exit {wgetCode}): {wgetErr.Trim()}");
        }

        // Build the execution script
        var jobBase2 = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, cfg.JobPath);
        var consoleTextUrl = $"{jobBase2}/lastSuccessfulBuild/consoleText";

        var hashExts = cfg.LinuxHashExtensions
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var script = MakeBash(cfg, remoteWork, remoteEvidence, remoteArtifactPath, consoleTextUrl, hashExts);
        var localScript = Path.Combine(cfg.ScriptsDir, "run_last_success.sh");
        Directory.CreateDirectory(cfg.ScriptsDir);
        await File.WriteAllTextAsync(localScript, script, new UTF8Encoding(false));

        // SCP the script to Linux and execute
        Console.WriteLine($"> SCP script → {cfg.LinuxUser}@{cfg.LinuxHost}:{remoteScript}");
        var (scpScriptCode, _, scpScriptErr) = await SshHelper.RunScpAsync(cfg, localScript, remoteScript);
        if (scpScriptCode != 0)
            throw new InvalidOperationException($"SCP script failed (exit {scpScriptCode}): {scpScriptErr.Trim()}");

        Console.WriteLine("> Executing post-build script on Linux...");
        var (code, so, se) = await SshHelper.RunSshAsync(cfg,
            $"chmod +x '{Esc(remoteScript)}' && '{Esc(remoteScript)}'");

        await File.WriteAllTextAsync(Path.Combine(cfg.ScriptsDir, "postbuild_stdout.log"), so);
        await File.WriteAllTextAsync(Path.Combine(cfg.ScriptsDir, "postbuild_stderr.log"), se);
        await File.WriteAllTextAsync(Path.Combine(cfg.ScriptsDir, "exit_code.txt"), code.ToString());

        if (code != 0)
            Console.WriteLine($"[warn] Post-build script exited with code {code}. Check logs.");

        // Copy evidence back
        var localLinuxDir = Path.Combine(cfg.RunDir, "linux");
        Directory.CreateDirectory(localLinuxDir);
        Console.WriteLine($"> SCP evidence ← {cfg.LinuxUser}@{cfg.LinuxHost}:{remoteEvidence}");
        await SshHelper.RunScpRecursiveDownloadAsync(cfg, remoteEvidence, localLinuxDir);
    }

    /// <summary>
    /// Queries Jenkins API to find the actual make-*papush*.sh artifact name
    /// under the tools/ folder of the last successful build.
    /// </summary>
    private static async Task<string?> FindMakePapushArtifactNameAsync(Settings cfg)
    {
        try
        {
            var jenkins = new JenkinsClient(cfg);
            var apiUrl = $"{jenkins.JobBaseUrl}/lastSuccessfulBuild/api/json?tree=artifacts[relativePath]";
            using var http = new HttpClient();
            var creds = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{cfg.JenkinsUser}:{cfg.JenkinsToken}"));
            http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", creds);

            var json = await http.GetStringAsync(apiUrl);
            using var doc = System.Text.Json.JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("artifacts", out var artifacts))
            {
                foreach (var artifact in artifacts.EnumerateArray())
                {
                    var relativePath = artifact.GetProperty("relativePath").GetString();
                    if (relativePath is null) continue;

                    var name = Path.GetFileName(relativePath);
                    if (name.StartsWith("make-", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("papush", StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine($"> Found artifact: {name}");
                        return name;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Could not query Jenkins artifacts: {ex.Message}");
        }

        return null;
    }

    private static string MakeBash(
        Settings cfg,
        string workDir,
        string evidenceDir,
        string artifactPath,
        string consoleTextUrl,
        string[] hashExts)
    {
        var globPatterns = string.Join(" ", hashExts.Select(e => $"*.{e}"));

        // Determine product name for the build log
        var productName = !string.IsNullOrWhiteSpace(cfg.LinuxProductName)
            ? cfg.LinuxProductName
            : "build";

        // Determine the installer root discovery
        string installerRootCmd;
        if (!string.IsNullOrWhiteSpace(cfg.LinuxWorkDir))
        {
            installerRootCmd = $@"
INSTALLER_ROOT='{Esc(cfg.LinuxWorkDir)}'
if [ ! -d ""$$INSTALLER_ROOT"" ]; then
  echo ""[warn] Configured WorkDir not found: $$INSTALLER_ROOT""
  INSTALLER_ROOT=$$(find ""$$WORK"" -maxdepth 1 -type d ! -name work | sort | tail -n1)
fi";
        }
        else
        {
            installerRootCmd = @"
INSTALLER_ROOT=$$(find ""$$WORK"" -maxdepth 1 -type d ! -name work ! -name artifacts | sort | tail -n1)";
        }

        return $@"#!/usr/bin/env bash
set -euo pipefail
WORK='{Esc(workDir)}'
EVIDENCE='{Esc(evidenceDir)}'
ARTIFACT='{Esc(artifactPath)}'
CONSOLE_URL='{Esc(consoleTextUrl)}'

mkdir -p ""$$WORK"" ""$$EVIDENCE""
cd ""$$WORK""

# ── Phase 1: Execute the build artifact ──
cp ""$$ARTIFACT"" ""$$WORK/$$(basename ""$$ARTIFACT"")""
chmod 777 ""$$WORK/$$(basename ""$$ARTIFACT"")""
./$$(basename ""$$ARTIFACT"")

# ── Phase 2: Discover installer root ──
{installerRootCmd}

if [ -z ""$${{INSTALLER_ROOT:-}}"" ]; then
  INSTALLER_ROOT=""$$WORK""
  echo '[info] No installer folder found — using work dir.'
fi

echo ""[info] Installer root: $$INSTALLER_ROOT""

# ── Phase 3: SHA1 checksums for matching artifacts ──
sha1_into_witness() {{
  local f=""$$1""
  local p=""$$(dirname ""$$f"")""
  local g=""$$(dirname ""$$p"")""
  local wb=""$$g/WitnessBuild""
  mkdir -p ""$$wb""
  local b=""$$(basename ""$$f"")""
  (cd ""$$p""; sha1sum ""$$b"") > ""$$wb/$$b.sha1""
  echo ""  ✔ sha1sum: $$b""
}}

# Find and hash all matching artifacts in Image/ and Src/ folders
while IFS= read -r -d '' f; do
  sha1_into_witness ""$$f""
done < <(find ""$$INSTALLER_ROOT"" -type f \( {string.Join(" -o ", hashExts.Select(e => $@"-name '*.{e}'"))} \) -print0 2>/dev/null)

# ── Phase 4: Download Jenkins build log ──
FIRST_WB=$$(find ""$$INSTALLER_ROOT"" -maxdepth 2 -type d -name 'WitnessBuild' | sort | head -n1)
if [ -z ""$$FIRST_WB"" ]; then
  FIRST_WB=""$$WORK/WitnessBuild""
  mkdir -p ""$$FIRST_WB""
fi

LOG_NAME='{Esc(productName)}_build.log'
wget -q ""$$CONSOLE_URL"" -O ""$$FIRST_WB/$$LOG_NAME""
sha1sum ""$$FIRST_WB/$$LOG_NAME"" > ""$$FIRST_WB/$${{LOG_NAME}}.sha1""
echo ""  ✔ Build log: $$LOG_NAME""

# ── Phase 5: Collect all evidence ──
while IFS= read -r -d '' wb; do
  name=""$$(basename ""$$(dirname ""$$wb"")"")_WitnessBuild""
  dest=""$$EVIDENCE/$$name""
  mkdir -p ""$$dest""
  cp -r ""$$wb/."" ""$$dest/""
  echo ""  ✔ Collected: $$name""
done < <(find ""$$INSTALLER_ROOT"" -type d -name ""WitnessBuild"" -print0)

echo
echo '════════════════════════════════════════════════════════'
echo '  ✔ LinuxPostBuild evidence collection complete'
echo '════════════════════════════════════════════════════════'
";
    }

    private static string Esc(string s) => s.Replace("'", "'\\''");
}