using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using WitnessBuild.Stages;

namespace WitnessBuild;

static class Program
{
    [STAThread]
    static int Main()
    {
        return RunStaAsync(MainAsync).GetAwaiter().GetResult();
    }

    static async Task<int> MainAsync()
    {
        // Load settings from appsettings.json first — tolerant of missing fields
        // because the SettingsForm will let the user fill them in.
        Settings cfg = Settings.LoadFromEnv(enforceRequired: false);

        Console.OutputEncoding = Encoding.UTF8;

        // ══════════════════════════════════════════════════════════════════
        // Show Settings UI — let user verify & save before anything starts
        // ══════════════════════════════════════════════════════════════════
        NativeMethods.MinimizeConsole();

        var appsettingsPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
        var form = new SettingsForm(cfg, appsettingsPath);
        form.ShowDialog();

        if (!form.RunRequested)
        {
            NativeMethods.RestoreConsole();
            Console.WriteLine("> User cancelled. Exiting.");
            return 0;
        }

        // Re-load settings (form saved them to appsettings.json)
        // This is the ONLY RunId that matters — all directories use this one.
        // This call WILL throw if required fields are still empty — that's correct.
        cfg = Settings.LoadFromEnv();
        EnsureRunDirectories(cfg);

        NativeMethods.RestoreConsole();

        // ══════════════════════════════════════════════════════════════════
        // Stage 1 — Pre-flight checks
        // ══════════════════════════════════════════════════════════════════
        Console.WriteLine("\n═══ Stage 1: Pre-flight checks ═══");
        var preFlight = new PreFlightChecker(cfg);
        if (!await preFlight.RunAsync())
        {
            Console.Error.WriteLine("✖ Pre-flight failed. Aborting.");
            return 1;
        }

        PresentationManager? presentation = null;
        int buildNumber = 0;
        JenkinsBuildRunner.BuildResult? buildResult = null;
        string? artifactUrl = null;
        string? artifactFileName = null;
        string? buildUrl = null;

        try
        {
            // ══════════════════════════════════════════════════════════════
            // Stage 2 — PowerPoint & Recording
            // ══════════════════════════════════════════════════════════════
            presentation = new PresentationManager(cfg);

            Console.WriteLine("\n═══ Stage 2: PowerPoint & Recording ═══");
            if (!await presentation.OpenAndCreateTitleSlideAsync())
                throw new InvalidOperationException("Failed to open PowerPoint.");

            await presentation.MaximizeFullScreenAsync();
            await presentation.StartRecordingAsync();
            await Task.Delay(cfg.RecordingDelayMs);

            NativeMethods.MinimizeConsole();

            // ══════════════════════════════════════════════════════════════
            // Stage 3 — Jenkins Build
            // ══════════════════════════════════════════════════════════════
            Console.WriteLine("\n═══ Stage 3: Jenkins Build ═══");

            var buildRunner = new JenkinsBuildRunner(cfg);
            var buildStart = DateTimeOffset.UtcNow;

            (buildNumber, buildUrl) = await buildRunner.TriggerAndWaitForStartAsync();

            await presentation.BringToForegroundAsync();
            presentation.AddBuildInProgressSlide(cfg.JobPath, buildNumber, buildUrl);
            Console.WriteLine($"> Slide 2: Build #{buildNumber} In Progress");
            await Task.Delay(cfg.SlideHoldSeconds * 1000);
            await presentation.MinimizeAsync();

            await JenkinsBuildRunner.OpenBuildConsoleAsync(buildUrl);

            buildResult = await buildRunner.WaitForCompletionAsync(buildNumber, buildUrl, buildStart);

            // ══════════════════════════════════════════════════════════════
            // Validate Build Result — trigger rollback if build failed
            // ══════════════════════════════════════════════════════════════
            if (buildResult.HasValue && buildResult.Value.Result != "SUCCESS")
            {
                var buildStatus = buildResult.Value.Result;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n✖ Jenkins build #{buildNumber} failed with status: {buildStatus}");
                Console.ResetColor();
                throw new InvalidOperationException($"Jenkins build failed: {buildStatus}");
            }

            Console.WriteLine("> Navigating to build page...");
            await JenkinsBuildRunner.OpenBuildMainPageAsync(buildUrl);

            (artifactUrl, artifactFileName) =
                await buildRunner.GetMakePapushArtifactUrlAsync(buildNumber);

            // ══════════════════════════════════════════════════════════════
            // Stage 4 — SSH: wget & Execute
            // ══════════════════════════════════════════════════════════════
            Console.WriteLine("\n═══ Stage 4: SSH — wget & Execute ═══");
            var scriptRunner = new ConsoleScriptRunner(cfg, artifactUrl, artifactFileName);
            await scriptRunner.RunAsync();

            // ══════════════════════════════════════════════════════════════
            // Stage 5 — Finalize
            // ══════════════════════════════════════════════════════════════
            Console.WriteLine("\n═══ Stage 5: Finalize ═══");

            NativeMethods.RestoreConsole();

            // Maximize PPT so Thank You slide is fully visible in the recording
            await presentation.MaximizeFullScreenAsync();
            await presentation.BringToForegroundAsync();

            if (buildResult.HasValue)
                presentation.AddThankYouSlide(
                    buildResult.Value.BuildNumber,
                    buildResult.Value.Result,
                    buildResult.Value.BuildDuration);
            else
                presentation.AddThankYouSlide(0, "N/A", TimeSpan.Zero);

            // Hold Thank You slide on screen long enough for the recording to capture it
            await Task.Delay(cfg.SlideHoldSeconds * 1000);
            await presentation.StopRecordingAndSaveAsync();

            if (buildResult.HasValue)
            {
                var evidenceWriter = new EvidenceWriter(cfg);
                evidenceWriter.Write(buildResult.Value);
            }

            // ── Summary ──
            Console.WriteLine();
            Console.WriteLine("╔══════════════════════════════════════════╗");
            Console.WriteLine("║            Run Complete                  ║");
            Console.WriteLine("╠══════════════════════════════════════════╣");
            Console.WriteLine("║  Stage 1 Pre-flight  : ✔ RAN           ║");
            Console.WriteLine("║  Stage 2 PPT         : ✔ RAN           ║");
            Console.WriteLine("║  Stage 3 Jenkins     : ✔ RAN           ║");
            Console.WriteLine("║  Stage 4 Linux/SSH   : ✔ RAN           ║");
            Console.WriteLine("║  Stage 5 Evidence    : ✔ RAN           ║");
            Console.WriteLine("╚══════════════════════════════════════════╝");

            if (buildResult.HasValue)
            {
                var r = buildResult.Value;
                Console.WriteLine($"✔ Done. Build #{r.BuildNumber} — {r.Result}");
                Console.WriteLine($"   Evidence at: {cfg.RunDir}");
                return r.Result == "SUCCESS" ? 0 : 1;
            }

            Console.WriteLine($"✔ Done. Evidence at: {cfg.RunDir}");
            return 0;
        }
        catch (Exception ex)
        {
            NativeMethods.RestoreConsole();
            await Console.Error.WriteLineAsync($"\n✖ Fatal error: {ex.Message}");

            var rollback = new RollbackManager(cfg);
            await rollback.ExecuteAsync(presentation, buildNumber, ex);

            return 1;
        }
        finally
        {
            NativeMethods.RestoreConsole();
            presentation?.Dispose();
        }
    }

    /// <summary>
    /// Creates all required run directories for the current RunId.
    /// Called once after the user clicks Run and settings are re-loaded.
    /// </summary>
    private static void EnsureRunDirectories(Settings cfg)
    {
        string[] dirs =
        [
            cfg.RunDir,
            cfg.JenkinsDir,
            cfg.ArtifactsDir,
            cfg.ScriptsDir,
            cfg.SecurityDir,
            cfg.MediaDir
        ];

        foreach (var dir in dirs)
            Directory.CreateDirectory(dir);

        Console.WriteLine($"> Run directories created for: {cfg.RunId}");
    }

    static Task<T> RunStaAsync<T>(Func<Task<T>> func)
    {
        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new WindowsFormsSynchronizationContext());

            async void RunAndExit()
            {
                try { var result = await func(); tcs.SetResult(result); }
                catch (Exception ex) { tcs.SetException(ex); }
                finally { Application.ExitThread(); }
            }

            SynchronizationContext.Current!.Post(_ => RunAndExit(), null);
            Application.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }
}