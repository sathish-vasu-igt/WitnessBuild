using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using WitnessBuild.UI;

namespace WitnessBuild.Stages;

/// <summary>
/// Stage 4: Open a visible SSH terminal, wget the make-*-papush.sh,
/// execute it, then walk through each output folder doing sha1sum —
/// all typed slowly so the screen recording looks realistic.
/// Uses configurable settings from LinuxScript section.
/// </summary>
internal sealed class ConsoleScriptRunner
{
    private readonly Settings _cfg;
    private readonly string? _artifactUrl;
    private readonly string? _artifactFileName;

    public ConsoleScriptRunner(Settings cfg, string? artifactUrl, string? artifactFileName)
    {
        _cfg = cfg;
        _artifactUrl = artifactUrl;
        _artifactFileName = artifactFileName;
    }

    public async Task RunAsync()
    {
        if (!_cfg.HasLinux)
        {
            Console.WriteLine("> No Linux host configured — skipping.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_artifactUrl) || string.IsNullOrWhiteSpace(_artifactFileName))
        {
            Console.WriteLine("[warn] No artifact URL — skipping Linux wget step.");
            return;
        }

        var remoteDir = $"{_cfg.LinuxDestDir!.TrimEnd('/')}/{_cfg.RunId}";

        try
        {
            Console.WriteLine("> Generating witness script...");
            var script = BuildWitnessScript(remoteDir);

            Directory.CreateDirectory(_cfg.ScriptsDir);
            await File.WriteAllTextAsync(
                Path.Combine(_cfg.ScriptsDir, "witness_script.sh"), script);

            var remoteScriptPath = $"{remoteDir}/witness_run.sh";
            await UploadScriptAsync(script, remoteScriptPath);

            Console.WriteLine("> Opening SSH terminal (visible for recording)...");
            var sshProc = OpenVisibleSshTerminal(remoteScriptPath);

            if (sshProc != null)
            {
                await WaitForSshTerminalAsync(sshProc, timeoutMs: 600_000);
            }
            else
            {
                Console.WriteLine("[warn] Visible terminal failed — running headless.");
                await RunHeadlessAsync(remoteScriptPath);
            }

            Console.WriteLine("> Copying evidence from Linux to Windows...");
            await CopyEvidenceToLocalAsync(remoteDir);

            Console.WriteLine("> ✔ Stage 4 completed.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"✖ Linux step failed: {ex.Message}");
            throw;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Build the bash script using configurable settings
    // ══════════════════════════════════════════════════════════════════════

    private string BuildWitnessScript(string remoteDir)
    {
        var consoleUrl = $"{JenkinsClient.BuildJobBaseUrl(_cfg.JenkinsUrl, _cfg.JobPath)}" +
                         $"/lastSuccessfulBuild/consoleText";

        var esc = (string s) => s.Replace("'", "'\\''");

        // Read settings with defaults
        int typingDelay = _cfg.LinuxTypingDelayMs;
        int cmdPause = _cfg.LinuxCommandPauseMs;
        var hashExts = _cfg.LinuxHashExtensions
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var sb = new StringBuilder();
        sb.AppendLine("#!/usr/bin/env bash");
        sb.AppendLine("set -e");
        sb.AppendLine();

        // ── typecmd: types each character slowly, then executes ──
        sb.AppendLine("typecmd() {");
        sb.AppendLine("  local cmd=\"$*\"");
        sb.AppendLine("  printf '\\n\\033[1;32m%s@%s:\\033[1;34m%s\\033[0m\\n' \"$(whoami)\" \"$(hostname)\" \"$(pwd)\"");
        sb.AppendLine("  printf '\\033[1;32m$ \\033[0m'");
        sb.AppendLine("  for (( i=0; i<${#cmd}; i++ )); do");
        sb.AppendLine("    printf '%s' \"${cmd:$i:1}\"");
        sb.AppendLine($"    sleep 0.{typingDelay:D3}");
        sb.AppendLine("  done");
        sb.AppendLine("  echo");
        sb.AppendLine("  sleep 0.3");
        sb.AppendLine("  eval \"$cmd\"");
        sb.AppendLine($"  sleep {cmdPause / 1000.0:F1}");
        sb.AppendLine("}");
        sb.AppendLine();

        sb.AppendLine("banner() {");
        sb.AppendLine("  echo; echo '════════════════════════════════════════════════════════'");
        sb.AppendLine("  echo \"  $1\"");
        sb.AppendLine("  echo '════════════════════════════════════════════════════════'");
        sb.AppendLine("  sleep 1.5");
        sb.AppendLine("}");
        sb.AppendLine();

        // ── Build the find pattern for hash extensions ──
        // e.g. -name '*.tar.gz' -o -name '*.tgz'
        var findPattern = string.Join(" -o ", hashExts.Select(e => $"-name '*.{e}'"));
        var globPatterns = string.Join(" ", hashExts.Select(e => $"*.{e}"));

        // ════════════════════════════════════════════════════════
        // Phase 1: wget + chmod + execute
        // ════════════════════════════════════════════════════════
        sb.AppendLine("banner 'Phase 1: Download and run build script'");
        sb.AppendLine($"mkdir -p '{esc(remoteDir)}'");
        sb.AppendLine($"cd '{esc(remoteDir)}'");
        sb.AppendLine();
        sb.AppendLine($"typecmd wget '{esc(_artifactUrl!)}' -O '{esc(_artifactFileName!)}'");
        sb.AppendLine($"typecmd chmod 777 {esc(_artifactFileName!)}");
        sb.AppendLine($"typecmd ./{esc(_artifactFileName!)}");
        sb.AppendLine();

        sb.AppendLine("if [ $? -ne 0 ]; then");
        sb.AppendLine("  echo '❌ make-papush script failed. Stopping witness generation.'");
        sb.AppendLine("  exit 1");
        sb.AppendLine("fi");
        sb.AppendLine("echo '✅ make-papush script completed successfully.'");
        sb.AppendLine();

        // ════════════════════════════════════════════════════════
        // Phase 2: Discover the installer root
        // ════════════════════════════════════════════════════════
        sb.AppendLine("banner 'Phase 2: Discover output folders'");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(_cfg.LinuxWorkDir))
        {
            // User specified exact work directory
            sb.AppendLine($"INSTALLER_ROOT='{esc(_cfg.LinuxWorkDir)}'");
            sb.AppendLine("if [ ! -d \"$INSTALLER_ROOT\" ]; then");
            sb.AppendLine("  echo \"[warn] Configured WorkDir not found: $INSTALLER_ROOT\"");
            sb.AppendLine("  INSTALLER_ROOT=$(find /root -maxdepth 1 -type d -name 'tmp_papush_*' | sort | tail -n1)");
            sb.AppendLine("fi");
        }
        else
        {
            // Auto-discover
            sb.AppendLine("INSTALLER_ROOT=$(find /root -maxdepth 1 -type d -name 'tmp_papush_*' | sort | tail -n1)");
        }

        sb.AppendLine("if [ -z \"$INSTALLER_ROOT\" ]; then");
        sb.AppendLine($"  INSTALLER_ROOT='{esc(remoteDir)}'");
        sb.AppendLine("  echo '[info] No installer folder found — using run dir.'");
        sb.AppendLine("fi");
        sb.AppendLine();
        sb.AppendLine("typecmd cd \"$INSTALLER_ROOT\"");
        sb.AppendLine("typecmd ls");
        sb.AppendLine();

        // ════════════════════════════════════════════════════════
        // Phase 3: Walk each product folder, sha1sum artifacts
        // ════════════════════════════════════════════════════════
        sb.AppendLine("banner 'Phase 3: SHA1 checksums for each product'");
        sb.AppendLine();
        sb.AppendLine("PRODUCT_DIRS=$(find \"$INSTALLER_ROOT\" -mindepth 1 -maxdepth 1 -type d | sort)");
        sb.AppendLine();
        sb.AppendLine("for PROD_DIR in $PRODUCT_DIRS; do");
        sb.AppendLine("  PROD_NAME=$(basename \"$PROD_DIR\")");
        sb.AppendLine("  banner \"Processing: $PROD_NAME\"");
        sb.AppendLine();
        sb.AppendLine("  typecmd cd \"$PROD_DIR\"");
        sb.AppendLine("  typecmd ls");
        sb.AppendLine();

        // Image/ → sha1sum
        sb.AppendLine("  if [ -d \"$PROD_DIR/Image\" ]; then");
        sb.AppendLine("    mkdir -p \"$PROD_DIR/WitnessBuild\"");
        sb.AppendLine("    typecmd cd \"$PROD_DIR/Image\"");
        sb.AppendLine("    typecmd ls");
        sb.AppendLine($"    for f in {globPatterns}; do");
        sb.AppendLine("      [ -f \"$f\" ] || continue");
        sb.AppendLine("      typecmd \"sha1sum $f > ../WitnessBuild/${f}.sha1\"");
        sb.AppendLine("    done");
        sb.AppendLine("    typecmd cd ..");
        sb.AppendLine("  fi");
        sb.AppendLine();

        // Src/ → sha1sum
        sb.AppendLine("  if [ -d \"$PROD_DIR/Src\" ]; then");
        sb.AppendLine("    mkdir -p \"$PROD_DIR/WitnessBuild\"");
        sb.AppendLine("    typecmd cd \"$PROD_DIR/Src\"");
        sb.AppendLine("    typecmd ls");
        sb.AppendLine($"    for f in {globPatterns}; do");
        sb.AppendLine("      [ -f \"$f\" ] || continue");
        sb.AppendLine("      typecmd \"sha1sum $f > ../WitnessBuild/${f}.sha1\"");
        sb.AppendLine("    done");
        sb.AppendLine("    typecmd cd ..");
        sb.AppendLine("  fi");
        sb.AppendLine();

        // Show WitnessBuild/
        sb.AppendLine("  if [ -d \"$PROD_DIR/WitnessBuild\" ]; then");
        sb.AppendLine("    typecmd cd \"$PROD_DIR/WitnessBuild\"");
        sb.AppendLine("    typecmd ls");
        sb.AppendLine("    for sha in *.sha1; do");
        sb.AppendLine("      [ -f \"$sha\" ] || continue");
        sb.AppendLine("      typecmd cat \"$sha\"");
        sb.AppendLine("    done");
        sb.AppendLine("  fi");
        sb.AppendLine();
        sb.AppendLine("done");
        sb.AppendLine();

        // ════════════════════════════════════════════════════════
        // Phase 4: Download Jenkins build log
        // ════════════════════════════════════════════════════════
        sb.AppendLine("banner 'Phase 4: Download Jenkins build log'");
        sb.AppendLine();
        sb.AppendLine("FIRST_WB=$(find \"$INSTALLER_ROOT\" -maxdepth 2 -type d -name 'WitnessBuild' | sort | head -n1)");
        sb.AppendLine("if [ -n \"$FIRST_WB\" ]; then");
        sb.AppendLine("  typecmd cd \"$FIRST_WB\"");
        sb.AppendLine("  typecmd ls");
        sb.AppendLine();
        sb.AppendLine($"  typecmd wget '{esc(consoleUrl)}' -O console");
        sb.AppendLine("  typecmd ls");
        sb.AppendLine();

        // Build log name: use configured product name or derive from folder
        if (!string.IsNullOrWhiteSpace(_cfg.LinuxProductName))
        {
            sb.AppendLine($"  LOG_NAME='{esc(_cfg.LinuxProductName)}_build.log'");
        }
        else
        {
            sb.AppendLine("  PARENT=$(basename $(dirname \"$FIRST_WB\"))");
            sb.AppendLine("  LOG_NAME=$(echo \"$PARENT\" | sed 's/^[0-9]*_//; s/_[0-9].*//; s/_//g' | tr '[:upper:]' '[:lower:]')_build.log");
        }

        sb.AppendLine();
        sb.AppendLine("  typecmd mv console \"$LOG_NAME\"");
        sb.AppendLine("  typecmd ls");
        sb.AppendLine("  typecmd \"sha1sum $LOG_NAME > ${LOG_NAME}.sha1\"");
        sb.AppendLine("  typecmd cat \"${LOG_NAME}.sha1\"");
        sb.AppendLine("fi");
        sb.AppendLine();

        // ════════════════════════════════════════════════════════
        // Phase 4.5: Run custom post-commands (if any)
        // ════════════════════════════════════════════════════════
        if (!string.IsNullOrWhiteSpace(_cfg.LinuxPostCommands))
        {
            sb.AppendLine("banner 'Custom post-build commands'");
            var lines = _cfg.LinuxPostCommands
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var line in lines)
            {
                if (line.StartsWith('#'))
                {
                    sb.AppendLine($"  echo '{esc(line)}'");
                }
                else
                {
                    sb.AppendLine($"  typecmd {line}");
                }
            }
            sb.AppendLine();
        }

        // ════════════════════════════════════════════════════════
        // Phase 4.6: Run custom script (discovered or uploaded)
        //
        // Two modes:
        //   A) Auto-discovered: SSH into Linux, discover services under
        //      LinuxPushFolder, generate flat explicit commands per service
        //      (no loops — human-readable for regulatory/witness evidence).
        //   B) Uploaded script: Read from CustomScriptPath, replace
        //      placeholders, and embed line-by-line with typecmd.
        //
        // Discovered scripts take priority when LinuxPushFolder is set
        // and the host is reachable. Falls back to uploaded script.
        // ════════════════════════════════════════════════════════
        var customScriptGenerated = false;

        // Mode A: Auto-discovery — flat, explicit, no loops
        if (!string.IsNullOrWhiteSpace(_cfg.LinuxPushFolder))
        {
            try
            {
                Console.WriteLine($"> Discovering services under {_cfg.LinuxPushFolder}...");
                var services = ScriptBuilder.DiscoverRemoteServicesAsync(_cfg, _cfg.LinuxPushFolder)
                    .GetAwaiter().GetResult();

                if (services.Count > 0)
                {
                    Console.WriteLine($"> Found {services.Count} service(s) — generating flat witness commands.");
                    sb.AppendLine("banner 'Custom script: Discovered services verification'");
                    sb.AppendLine();

                    // Generate flat, explicit per-service commands (no loops in output)
                    var pushFolder = _cfg.LinuxPushFolder;

                    sb.AppendLine($"typecmd cd '{esc(pushFolder)}'");
                    sb.AppendLine("typecmd ls");
                    sb.AppendLine();

                    // Pick a service for the build log
                    var buildLogService = services.FirstOrDefault(s =>
                        s.ServiceFolder.Contains("Service", StringComparison.OrdinalIgnoreCase))
                        ?? services[0];

                    // ── Explicit per-service commands ──
                    foreach (var svc in services)
                    {
                        sb.AppendLine($"# ── {svc.ServiceFolder} / {svc.VersionFolder} ──");
                        sb.AppendLine($"typecmd cd '{esc(pushFolder)}'");
                        sb.AppendLine($"typecmd cd '{esc(svc.FullPath)}'");
                        sb.AppendLine("typecmd ls");
                        sb.AppendLine();

                        if (svc.Buckets.Sum(b => b.Files.Count) > 0)
                        {
                            sb.AppendLine($"mkdir -p '{esc(svc.FullPath)}/WitnessBuild'");
                            foreach (var bucket in svc.Buckets)
                            {
                                if (bucket.Files.Count == 0) continue;
                                sb.AppendLine($"typecmd cd '{esc(bucket.DirName)}'");
                                sb.AppendLine("typecmd ls");
                                foreach (var file in bucket.Files)
                                {
                                    sb.AppendLine($"typecmd \"sha1sum {file} > ../WitnessBuild/{file}.sha1\"");
                                }
                                sb.AppendLine("typecmd cd ..");
                            }
                        }

                        sb.AppendLine();
                    }

                    // ── Jenkins build log (once, in first WitnessBuild) ──
                    if (!string.IsNullOrWhiteSpace(consoleUrl))
                    {
                        var logName = !string.IsNullOrWhiteSpace(_cfg.LinuxProductName)
                            ? $"{_cfg.LinuxProductName}_build.log"
                            : "build.log";

                        sb.AppendLine("# ── Jenkins build log ──");
                        sb.AppendLine($"typecmd cd '{esc(buildLogService.FullPath)}/WitnessBuild'");
                        sb.AppendLine("typecmd ls");
                        sb.AppendLine($"typecmd wget '{esc(consoleUrl)}'");
                        sb.AppendLine("typecmd ls");
                        sb.AppendLine($"typecmd mv console '{esc(logName)}'");
                        sb.AppendLine("typecmd ls");
                        sb.AppendLine($"typecmd \"sha1sum {logName} > {logName}.sha1\"");
                        sb.AppendLine();
                    }

                    // ── Display all evidence (explicit cat per service) ──
                    sb.AppendLine("# ── Verify checksums ──");
                    foreach (var svc in services)
                    {
                        if (svc.Buckets.Sum(b => b.Files.Count) > 0)
                        {
                            sb.AppendLine($"typecmd cd '{esc(svc.FullPath)}/WitnessBuild'");
                            sb.AppendLine("typecmd ls");
                            foreach (var bucket in svc.Buckets)
                                foreach (var file in bucket.Files)
                                    sb.AppendLine($"typecmd cat {file}.sha1");
                        }
                    }

                    // Show build log sha1 too
                    if (!string.IsNullOrWhiteSpace(consoleUrl))
                    {
                        var logName = !string.IsNullOrWhiteSpace(_cfg.LinuxProductName)
                            ? $"{_cfg.LinuxProductName}_build.log"
                            : "build.log";
                        sb.AppendLine($"typecmd cd '{esc(buildLogService.FullPath)}/WitnessBuild'");
                        sb.AppendLine($"typecmd cat {logName}.sha1");
                    }

                    sb.AppendLine();
                    customScriptGenerated = true;

                    // Save the discovered script separately for audit/reference
                    var discoveredScript = ScriptBuilder.GenerateDiscoveredScript(
                        pushFolder, services, consoleUrl, _cfg.LinuxProductName,
                        _artifactUrl, _artifactFileName);
                    Directory.CreateDirectory(_cfg.ScriptsDir);
                    File.WriteAllText(
                        Path.Combine(_cfg.ScriptsDir, "witness_discovered.sh"), discoveredScript);
                    Console.WriteLine("> ✔ Discovered script saved to witness_discovered.sh");
                }
                else
                {
                    Console.WriteLine("[info] No services discovered — falling back to uploaded script.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[warn] Auto-discovery failed: {ex.Message} — falling back to uploaded script.");
            }
        }

        // Mode B: Uploaded custom script (fallback)
        if (!customScriptGenerated &&
            !string.IsNullOrWhiteSpace(_cfg.CustomScriptPath) && File.Exists(_cfg.CustomScriptPath))
        {
            // Validate script before embedding
            var issues = ScriptBuilder.ValidateScript(_cfg.CustomScriptPath);
            if (issues.Count > 0)
            {
                Console.WriteLine("[warn] Custom script validation issues:");
                foreach (var issue in issues)
                    Console.WriteLine($"   ⚠ {issue}");
            }

            sb.AppendLine("banner 'Custom script execution'");
            var scriptLines = File.ReadAllLines(_cfg.CustomScriptPath);
            foreach (var raw in scriptLines)
            {
                // Replace placeholders with actual runtime values
                var line = raw.Trim()
                    .Replace("{ArtifactUrl}", _artifactUrl ?? "")
                    .Replace("{ArtifactFileName}", _artifactFileName ?? "")
                    .Replace("{BuildNumber}", "$(echo $BUILD_NUMBER 2>/dev/null || echo 'latest')")
                    .Replace("{PushFolder}", _cfg.LinuxPushFolder ?? "")
                    .Replace("{RemoteDir}", remoteDir)
                    .Replace("{ConsoleUrl}", consoleUrl ?? "")
                    .Replace("{ProductName}", _cfg.LinuxProductName ?? "");

                if (string.IsNullOrEmpty(line))
                {
                    sb.AppendLine();
                    continue;
                }
                if (line.StartsWith("#!/"))
                {
                    // Skip shebang
                    continue;
                }
                if (line.StartsWith('#'))
                {
                    // Preserve comments as echo output
                    sb.AppendLine($"echo '{esc(line)}'");
                    continue;
                }
                sb.AppendLine($"typecmd {line}");
            }
            sb.AppendLine();
        }

        // ════════════════════════════════════════════════════════
        // Phase 5: Collect evidence
        // ════════════════════════════════════════════════════════
        sb.AppendLine("banner 'Phase 5: Collect all evidence'");
        sb.AppendLine($"WITNESS_DIR='{esc(remoteDir)}/witness'");
        sb.AppendLine("mkdir -p \"$WITNESS_DIR\"");
        sb.AppendLine();
        sb.AppendLine("while IFS= read -r -d '' wb; do");
        sb.AppendLine("  PARENT_NAME=$(basename $(dirname \"$wb\"))");
        sb.AppendLine("  DEST=\"$WITNESS_DIR/${PARENT_NAME}_WitnessBuild\"");
        sb.AppendLine("  mkdir -p \"$DEST\"");
        sb.AppendLine("  cp -r \"$wb/.\" \"$DEST/\"");
        sb.AppendLine("  echo \"  ✔ Collected: $PARENT_NAME\"");
        sb.AppendLine("done < <(find \"$INSTALLER_ROOT\" -type d -name 'WitnessBuild' -print0)");
        sb.AppendLine();
        sb.AppendLine("typecmd ls -la \"$WITNESS_DIR/\"");
        sb.AppendLine();
        sb.AppendLine("echo");
        sb.AppendLine("echo '════════════════════════════════════════════════════════'");
        sb.AppendLine("echo '  ✔ Witness Build evidence collection complete'");
        sb.AppendLine("echo '════════════════════════════════════════════════════════'");

        return sb.ToString();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Upload / SSH / Evidence (unchanged)
    // ══════════════════════════════════════════════════════════════════════

    private async Task UploadScriptAsync(string scriptContent, string remoteScriptPath)
    {
        var localTmp = Path.Combine(Path.GetTempPath(), $"witness_{Guid.NewGuid():N}.sh");
        try
        {
            await File.WriteAllTextAsync(localTmp, scriptContent, new UTF8Encoding(false));
            var remoteParent = remoteScriptPath[..remoteScriptPath.LastIndexOf('/')];
            await SshHelper.RunSshAsync(_cfg, $"mkdir -p '{remoteParent}'");
            var (code, _, stderr) = await SshHelper.RunScpAsync(_cfg, localTmp, remoteScriptPath);
            if (code != 0)
                throw new InvalidOperationException($"SCP upload failed (exit {code}): {stderr.Trim()}");
            await SshHelper.RunSshAsync(_cfg, $"chmod +x '{remoteScriptPath}'");
            Console.WriteLine($"> ✔ Script uploaded: {remoteScriptPath}");
        }
        finally { try { File.Delete(localTmp); } catch { } }
    }

    private Process? OpenVisibleSshTerminal(string remoteScriptPath)
    {
        var sshArgs = $"-tt -i \"{_cfg.LinuxKeyPath}\" " +
                      $"-o StrictHostKeyChecking=accept-new " +
                      $"-o ServerAliveInterval=30 -o ServerAliveCountMax=120 " +
                      $"{_cfg.LinuxUser}@{_cfg.LinuxHost} " +
                      $"\"bash '{remoteScriptPath}'\"";
        try
        {
            // Use bat file with consistent dark theme (green-on-black)
            var batFile = Path.Combine(Path.GetTempPath(), $"witness_stage4_{DateTime.Now:yyyyMMdd_HHmmss}.bat");
            File.WriteAllText(batFile, $"@echo off\ncolor 0A\ntitle Witness Build - Stage 4\n{_cfg.SshPath} {sshArgs}\n");
            var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c start /max /wait \"Witness Build\" cmd /c \"{batFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc == null) { Console.WriteLine("[warn] SSH process null."); try { File.Delete(batFile); } catch { } return null; }
            Console.WriteLine($"> SSH terminal PID: {proc.Id}");
            return proc;
        }
        catch (Exception ex) { Console.WriteLine($"[warn] SSH launch failed: {ex.Message}"); return null; }
    }

    private async Task WaitForSshTerminalAsync(Process proc, int timeoutMs)
    {
        Console.WriteLine("> Waiting for SSH terminal to finish...");
        Directory.CreateDirectory(_cfg.ScriptsDir);
        var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            await proc.WaitForExitAsync(cts.Token);
            Console.WriteLine($"> SSH exited (code: {proc.ExitCode}).");
            await File.WriteAllTextAsync(
                Path.Combine(_cfg.ScriptsDir, "ssh_exit_code.txt"), proc.ExitCode.ToString());
            if (proc.ExitCode != 0) Console.WriteLine($"[warn] SSH code {proc.ExitCode}.");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[warn] SSH timed out — killing.");
            try { proc.Kill(entireProcessTree: true); } catch { }
        }
        finally { proc.Dispose(); }
        await Task.Delay(3000);
    }

    private async Task RunHeadlessAsync(string remoteScriptPath)
    {
        var (code, stdout, stderr) = await SshHelper.RunSshAsync(_cfg, $"bash '{remoteScriptPath}'");
        Directory.CreateDirectory(_cfg.ScriptsDir);
        await File.WriteAllTextAsync(Path.Combine(_cfg.ScriptsDir, "postbuild_stdout.log"), stdout);
        await File.WriteAllTextAsync(Path.Combine(_cfg.ScriptsDir, "postbuild_stderr.log"), stderr);
        await File.WriteAllTextAsync(Path.Combine(_cfg.ScriptsDir, "ssh_exit_code.txt"), code.ToString());
        if (code != 0) throw new InvalidOperationException($"Headless SSH failed (exit {code}): {stderr.Trim()}");
    }

    private async Task CopyEvidenceToLocalAsync(string remoteDir)
    {
        var remoteWitness = $"{remoteDir}/witness";
        var localLinuxDir = Path.Combine(_cfg.RunDir, "linux");
        Directory.CreateDirectory(localLinuxDir);
        Console.WriteLine($"> SCP ← {_cfg.LinuxUser}@{_cfg.LinuxHost}:{remoteWitness}/");
        var (code, _, stderr) = await SshHelper.RunScpRecursiveDownloadAsync(_cfg, remoteWitness, localLinuxDir);
        if (code != 0)
        {
            Console.WriteLine($"[warn] SCP failed (exit {code}): {stderr.Trim()}");
        }
        else
        {
            var files = Directory.Exists(localLinuxDir)
                ? Directory.GetFiles(localLinuxDir, "*", SearchOption.AllDirectories) : [];
            Console.WriteLine($"> ✔ Evidence copied: {files.Length} file(s)");
            foreach (var f in files)
                Console.WriteLine($"   • {Path.GetRelativePath(localLinuxDir, f)}");
        }
    }
}