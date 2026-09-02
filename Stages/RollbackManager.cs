using System;
using System.IO;
using System.Threading.Tasks;

namespace WitnessBuild.Stages;

/// <summary>
/// Handles full rollback on failure: stops recording, closes PPT,
/// deletes the Jenkins build, cleans up remote Linux folder, and removes the local run directory.
/// </summary>
internal sealed class RollbackManager
{
    private readonly Settings _cfg;

    public RollbackManager(Settings cfg)
    {
        _cfg = cfg;
    }

    /// <summary>
    /// Performs a full rollback. Each step is best-effort so one failure
    /// does not prevent the remaining cleanup from running.
    /// </summary>
    public async Task ExecuteAsync(PresentationManager? presentation, int buildNumber, Exception error)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("\n╔══════════════════════════════════════════════════════════╗");
        Console.WriteLine("║              ROLLBACK — Error Detected                  ║");
        Console.WriteLine("╚══════════════════════════════════════════════════════════╝");
        Console.ResetColor();
        Console.WriteLine($"> Error: {error.Message}");
        Console.WriteLine();

        // Step 1: Stop recording and close PowerPoint (discard — don't save)
        await StopRecordingAndClosePptAsync(presentation);

        // Step 2: Delete the Jenkins build
        if (!_cfg.DeleteFailedBuilds)
            await DeleteJenkinsBuildAsync(buildNumber);

        // Step 3: Clean up the remote Linux build folder
        await CleanRemoteLinuxFolderAsync();

        // Step 4: Delete the local run directory
        DeleteRunDirectory();

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("\n> Rollback complete. All artifacts from this run have been cleaned up.");
        Console.ResetColor();
    }

    // ── Step 1: Stop recording, close PPT without saving ───────────────────

    private async Task StopRecordingAndClosePptAsync(PresentationManager? presentation)
    {
        if (presentation is null)
        {
            Console.WriteLine("> [Rollback] PPT not started — nothing to close.");
            return;
        }

        Console.WriteLine("> [Rollback] Adding FAILED slide, saving recording, then closing PowerPoint...");
        try
        {
            // Bring PPT to foreground so Thank You slide is visible in the recording
            NativeMethods.RestoreConsole();
            await presentation.MaximizeFullScreenAsync();
            await presentation.BringToForegroundAsync();
            presentation.AddThankYouSlide(0, "FAILED", TimeSpan.Zero);
            await Task.Delay(5000);

            // Stop recording and SAVE (so evidence is preserved)
            await presentation.StopRecordingAndSaveAsync();
            Console.WriteLine("   ✔ Recording saved.");

            if (presentation.Pres != null)
            {
                try
                {
                    presentation.Pres.Save();
                    presentation.Pres.Close();
                    Console.WriteLine("   ✔ Presentation saved and closed.");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   [warn] Could not close presentation: {ex.Message}");
                }
            }

            if (presentation.Ppt != null)
            {
                try
                {
                    presentation.Ppt.Quit();
                    Console.WriteLine("   ✔ PowerPoint closed.");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   [warn] Could not quit PowerPoint: {ex.Message}");
                }
            }

            NativeMethods.RestoreConsole();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   [warn] Error during PPT rollback: {ex.Message}");
        }
    }

    // ── Step 2: Delete the Jenkins build ───────────────────────────────────

    private async Task DeleteJenkinsBuildAsync(int buildNumber)
    {
        if (buildNumber <= 0)
        {
            Console.WriteLine("> [Rollback] No Jenkins build was started — nothing to delete.");
            return;
        }

        if (!_cfg.DeleteFailedBuilds)
        {
            Console.WriteLine($"> [Rollback] DeleteFailedBuilds=false — keeping Jenkins build #{buildNumber} for analysis.");
            Console.WriteLine($"   View build console: {new JenkinsClient(_cfg).JobBaseUrl}/{buildNumber}/console");
            return;
        }

        Console.WriteLine($"> [Rollback] Deleting Jenkins build #{buildNumber}...");
        try
        {
            var jenkins = new JenkinsClient(_cfg);
            var deleted = await jenkins.DeleteBuildAsync(buildNumber);

            if (deleted)
            {
                Console.WriteLine($"   ✔ Jenkins build #{buildNumber} deleted.");
                
                // Set next build number to the same value so retry can reuse it
                Console.WriteLine($"> [Rollback] Setting next build number to #{buildNumber} (reuse same number on retry)...");
                var numberSet = await jenkins.SetNextBuildNumberAsync(buildNumber);
                
                if (numberSet)
                    Console.WriteLine($"   ✔ Next build will be #{buildNumber} (same number, no gap in history).");
                else
                    Console.WriteLine($"   ⚠ Could not set next build number. Next build will be #{buildNumber + 1}.");
            }
            else
            {
                Console.WriteLine($"   ⚠ Jenkins build #{buildNumber} could not be deleted (may require manual cleanup).");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   [warn] Failed to delete Jenkins build #{buildNumber}: {ex.Message}");
            Console.WriteLine($"   ⚠ Manual cleanup required: delete build #{buildNumber} from Jenkins.");
        }
    }

    // ── Step 3: Clean up the remote Linux build folder ─────────────────────

    private async Task CleanRemoteLinuxFolderAsync()
    {
        if (!_cfg.HasLinux)
        {
            Console.WriteLine("> [Rollback] No Linux host configured — skipping remote cleanup.");
            return;
        }

        var remoteRunDir = $"{_cfg.LinuxDestDir!.TrimEnd('/')}/{_cfg.RunId}";
        Console.WriteLine($"> [Rollback] Deleting remote folder: {_cfg.LinuxUser}@{_cfg.LinuxHost}:{remoteRunDir}");

        try
        {
            var (code, _, stderr) = await SshHelper.RunSshAsync(_cfg, $"rm -rf '{remoteRunDir}'");

            if (code == 0)
                Console.WriteLine($"   ✔ Remote folder deleted: {remoteRunDir}");
            else
                Console.WriteLine($"   [warn] Remote delete returned exit code {code}: {stderr.Trim()}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   [warn] Failed to delete remote folder: {ex.Message}");
            Console.WriteLine($"   ⚠ Manual cleanup required: rm -rf {remoteRunDir}");
        }
    }

    // ── Step 4: Delete the local run directory ─────────────────────────────

    private void DeleteRunDirectory()
    {
        var runDir = _cfg.RunDir;

        if (!Directory.Exists(runDir))
        {
            Console.WriteLine($"> [Rollback] Run directory does not exist: {runDir}");
            return;
        }

        Console.WriteLine($"> [Rollback] Deleting run directory: {runDir}");
        try
        {
            const int maxRetries = 3;
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    Directory.Delete(runDir, recursive: true);
                    Console.WriteLine($"   ✔ Run directory deleted: {runDir}");
                    return;
                }
                catch (IOException) when (attempt < maxRetries)
                {
                    Console.WriteLine($"   [warn] Directory locked — retrying in 2s (attempt {attempt}/{maxRetries})...");
                    Thread.Sleep(2000);
                }
                catch (UnauthorizedAccessException) when (attempt < maxRetries)
                {
                    Console.WriteLine($"   [warn] Access denied — retrying in 2s (attempt {attempt}/{maxRetries})...");
                    ClearReadOnlyAttributes(runDir);
                    Thread.Sleep(2000);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   [warn] Could not fully delete run directory: {ex.Message}");
            Console.WriteLine($"   ⚠ Manual cleanup required: delete {runDir}");
        }
    }

    private static void ClearReadOnlyAttributes(string dir)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var attrs = File.GetAttributes(file);
                if (attrs.HasFlag(FileAttributes.ReadOnly))
                    File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
            }
        }
        catch { /* best effort */ }
    }
}