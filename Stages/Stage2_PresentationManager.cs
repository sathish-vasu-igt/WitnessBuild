using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using PowerPoint = Microsoft.Office.Interop.PowerPoint;
using Office = Microsoft.Office.Core;

namespace WitnessBuild.Stages;

/// <summary>
/// Stage 2: Open PowerPoint, create a title slide, and start full-screen recording.
/// Supports PPT built-in Screen Recording with automatic FFmpeg fallback.
/// </summary>
internal sealed class PresentationManager : IDisposable
{
    private readonly Settings _cfg;

    private PowerPoint.Application? _ppt;
    private PowerPoint.Presentation? _pres;
    private Process? _ffmpegProc;
    private bool _usedPptRecording;
    private bool _disposed;
    private int _ffmpegSegment;  // tracks segment number if FFmpeg restarts

    public PowerPoint.Application? Ppt => _ppt;
    public PowerPoint.Presentation? Pres => _pres;
    public bool IsRecording => _usedPptRecording || (_ffmpegProc != null && !_ffmpegProc.HasExited);

    /// <summary>
    /// Checks if the recording is still active. If FFmpeg crashed, restarts it.
    /// </summary>
    public void EnsureRecordingActive()
    {
        if (_ffmpegProc != null && _ffmpegProc.HasExited)
        {
            Console.WriteLine($"[warn] FFmpeg recording died (exit code {_ffmpegProc.ExitCode}). Restarting with new segment...");
            _ffmpegProc.Dispose();
            _ffmpegProc = null;
            // Use a new segment filename to avoid overwriting existing recording
            _ffmpegSegment++;
            var videoPath = Path.Combine(_cfg.MediaDir, $"recording_{_cfg.RunId}_part{_ffmpegSegment}.mp4");
            _ffmpegProc = StartFfmpegRecording(videoPath, _cfg.FfmpegFramerate);
            _usedPptRecording = false;
        }
        else if (_ffmpegProc != null)
        {
            Console.WriteLine("> Recording active (FFmpeg running).");
        }
        else if (_usedPptRecording)
        {
            Console.WriteLine("> Recording active (PPT Screen Recording).");
        }
        else
        {
            Console.WriteLine("[warn] No recording is active!");
        }
    }

    public PresentationManager(Settings cfg)
    {
        _cfg = cfg;
    }

    // ── Slide styling helpers ──────────────────────────────────────────────

    private static int HexToBgr(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) return 0;
        int r = Convert.ToInt32(hex[..2], 16);
        int g = Convert.ToInt32(hex[2..4], 16);
        int b = Convert.ToInt32(hex[4..6], 16);
        return (b << 16) | (g << 8) | r;
    }

    private void StyleSlide(PowerPoint.Slide slide)
    {
        // Background color
        slide.FollowMasterBackground = Office.MsoTriState.msoFalse;
        slide.Background.Fill.Solid();
        slide.Background.Fill.ForeColor.RGB = HexToBgr(_cfg.PptBackgroundColor);

        // Title (Shape 1)
        var titleRange = slide.Shapes[1].TextFrame.TextRange;
        titleRange.Font.Name = _cfg.PptFontFamily;
        titleRange.Font.Size = _cfg.PptFontSize;
        titleRange.Font.Bold = Office.MsoTriState.msoTrue;
        titleRange.Font.Color.RGB = HexToBgr(_cfg.PptAccentColor);

        // Subtitle (Shape 2)
        var subRange = slide.Shapes[2].TextFrame.TextRange;
        subRange.Font.Name = _cfg.PptFontFamily;
        subRange.Font.Size = (int)(_cfg.PptFontSize * 0.5);
        subRange.Font.Color.RGB = HexToBgr(_cfg.PptTextColor);
    }

    // ── Open PPT and create title slide ────────────────────────────────────

    public async Task<bool> OpenAndCreateTitleSlideAsync()
    {
        try
        {
            _ppt = new PowerPoint.Application();
            _ppt.Visible = Office.MsoTriState.msoTrue;
            _pres = _ppt.Presentations.Add(Office.MsoTriState.msoTrue);
        }
        catch (COMException ex)
        {
            await Console.Error.WriteLineAsync($"✖ Failed to launch PowerPoint: {ex.Message}");
            return false;
        }

        var slide1 = _pres.Slides.Add(1, PowerPoint.PpSlideLayout.ppLayoutTitle);

        var title = string.IsNullOrWhiteSpace(_cfg.Slide1Title) ? _cfg.WitnessTitle : _cfg.Slide1Title;
        slide1.Shapes[1].TextFrame.TextRange.Text = title;

        var subtitle = _cfg.Slide1Subtitle
            .Replace("{RunId}", _cfg.RunId);
        slide1.Shapes[2].TextFrame.TextRange.Text = subtitle;

        StyleSlide(slide1);

        // Ensure the run directory exists before SaveAs
        Directory.CreateDirectory(_cfg.RunDir);

        _pres.SaveAs(_cfg.PptPath);
        Console.WriteLine($"> Presentation saved to: {_cfg.PptPath}");
        return true;
    }

    // ── Maximize PPT to full screen ────────────────────────────────────────

    public async Task MaximizeFullScreenAsync()
    {
        if (_ppt == null) return;

        Console.WriteLine("> Maximizing PowerPoint to full screen...");
        NativeMethods.MaximizeWindow(_ppt.HWND);
        NativeMethods.FocusWindow(_ppt.HWND);
        await Task.Delay(1000);
        Console.WriteLine("> ✔ PowerPoint maximized.");
    }

    // ── Start full-screen recording ────────────────────────────────────────

    public async Task StartRecordingAsync()
    {
        bool pptRecordingAvailable = CheckPptRecordingAvailable();

        if (!pptRecordingAvailable)
        {
            StartFfmpegFallback();
            return;
        }

        await StartPptRecordingAsync();
    }

    public async Task MinimizeAsync()
    {
        if (_ppt == null) return;
        NativeMethods.MinimizeWindow(_ppt.HWND);
        await Task.Delay(500);
    }

    public async Task BringToForegroundAsync()
    {
        if (_ppt == null) return;
        NativeMethods.FocusWindow(_ppt.HWND);
        await Task.Delay(800);
    }

    // ── Add "Build In Progress" slide with build number ────────────────────

    /// <summary>
    /// Adds Slide 2 "Build #N In Progress" and navigates to it.
    /// </summary>
    public void AddBuildInProgressSlide(string jobPath, int buildNumber, string buildUrl)
    {
        if (_pres == null) return;

        var progressSlide = _pres.Slides.Add(2, PowerPoint.PpSlideLayout.ppLayoutTitle);

        var title = _cfg.Slide2Title
            .Replace("{BuildNumber}", buildNumber.ToString());
        progressSlide.Shapes[1].TextFrame.TextRange.Text = title;

        var subtitle = _cfg.Slide2Subtitle
            .Replace("{JobPath}", jobPath)
            .Replace("{BuildNumber}", buildNumber.ToString())
            .Replace("{Timestamp}", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"))
            .Replace("{BuildUrl}", buildUrl);
        progressSlide.Shapes[2].TextFrame.TextRange.Text = subtitle;

        StyleSlide(progressSlide);

        _pres.Windows[1].View.GotoSlide(2);
        _pres.Save();
    }

    // ── Add "Thank You" slide ──────────────────────────────────────────────

    /// <summary>True when the PowerPoint presentation COM object is still open.</summary>
    private bool IsPresentationAlive()
    {
        if (_pres == null) return false;
        try { _ = _pres.Slides.Count; return true; }
        catch { return false; }
    }

    /// <summary>
    /// Reopens the saved deck if the presentation was closed during the run
    /// (e.g. PowerPoint was closed manually). Returns false if it cannot be reopened.
    /// </summary>
    public bool EnsurePresentationOpen()
    {
        if (IsPresentationAlive()) return true;

        Console.WriteLine("[warn] PowerPoint presentation was closed during the run — reopening the saved deck...");
        _pres = null;
        try
        {
            if (!File.Exists(_cfg.PptPath))
            {
                Console.WriteLine($"[warn] Saved deck not found: {_cfg.PptPath}");
                return false;
            }

            try { _ = _ppt?.Version; } catch { _ppt = null; }
            _ppt ??= new PowerPoint.Application();
            _ppt.Visible = Office.MsoTriState.msoTrue;
            _pres = _ppt.Presentations.Open(_cfg.PptPath,
                Office.MsoTriState.msoFalse, Office.MsoTriState.msoFalse, Office.MsoTriState.msoTrue);
            Console.WriteLine($"> ✔ Presentation reopened: {_cfg.PptPath}");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Could not reopen presentation: {ex.Message}");
            _pres = null;
            return false;
        }
    }

    public void AddThankYouSlide(int buildNumber, string result, TimeSpan duration)
    {
        if (_pres == null || _ppt == null) return;

        Console.WriteLine("> Adding 'Thank You' slide...");
        var slideCount = _pres.Slides.Count;
        var thankYouSlide = _pres.Slides.Add(slideCount + 1, PowerPoint.PpSlideLayout.ppLayoutTitle);

        thankYouSlide.Shapes[1].TextFrame.TextRange.Text = _cfg.Slide3Title;

        var subtitle = _cfg.Slide3Subtitle
            .Replace("{BuildNumber}", buildNumber.ToString())
            .Replace("{Result}", result)
            .Replace("{Duration}", duration.ToString(@"hh\:mm\:ss"))
            .Replace("{Timestamp}", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        thankYouSlide.Shapes[2].TextFrame.TextRange.Text = subtitle;

        StyleSlide(thankYouSlide);

        NativeMethods.FocusWindow(_ppt.HWND);
        _pres.Windows[1].View.GotoSlide(slideCount + 1);
        Console.WriteLine("> ✔ 'Thank You' slide added and displayed.");
    }

    // ── Stop recording and save ────────────────────────────────────────────

    public async Task StopRecordingAndSaveAsync()
    {
        if (_ffmpegProc != null)
        {
            Console.WriteLine("> Stopping FFmpeg recording...");
            await StopFfmpegRecordingAsync(_ffmpegProc, _cfg.FfmpegStopTimeoutSeconds * 1000);
            _ffmpegProc = null;
        }
        else if (_ppt != null)
        {
            Console.WriteLine("> Stopping PowerPoint Screen Recording...");
            try { NativeMethods.FocusWindow(_ppt.HWND); }
            catch (Exception ex) { Console.WriteLine($"[warn] Could not focus PowerPoint: {ex.Message}"); }
            await Task.Delay(500);
            InputSimulator.SendWinShift('Q');
            Console.WriteLine("> Waiting for PowerPoint to finalize the recording...");
            await WaitForRecordingEmbedAsync(maxWaitMs: 30_000);
            Console.WriteLine("> ✔ Recording stopped.");
        }

        NativeMethods.RestoreConsole();
        await Task.Delay(500);

        // A closed/crashed PowerPoint must not fail the run — the video is already on disk.
        if (EnsurePresentationOpen() && _pres != null)
        {
            try
            {
                _pres.Save();
                await Task.Delay(2000);
                _pres.Save();
                Console.WriteLine($"> Presentation saved: {_cfg.PptPath}");

                if (_usedPptRecording)
                {
                    await Task.Delay(2000);
                    Console.WriteLine("> Exporting PPT screen recording video to MediaDir...");
                    var exportedPath = Path.Combine(_cfg.MediaDir, $"recording_{_cfg.RunId}.mp4");
                    ExportPptRecordingToFile(_pres, exportedPath);
                }

                _pres.Close();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[warn] Could not save/close presentation: {ex.Message}");
            }
        }
        _pres = null;

        if (_ppt != null)
        {
            try
            {
                _ppt.Quit();
                Console.WriteLine("> PowerPoint closed.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[warn] Could not quit PowerPoint: {ex.Message}");
            }
            _ppt = null;
        }

        await Task.Delay(1000);
    }

    private async Task WaitForRecordingEmbedAsync(int maxWaitMs = 30_000)
    {
        var sw = Stopwatch.StartNew();
        long lastSize = -1;
        int stableCount = 0;
        const int stableThreshold = 3;

        while (sw.ElapsedMilliseconds < maxWaitMs)
        {
            await Task.Delay(2000);
            try
            {
                _pres?.Save();
                var fi = new FileInfo(_cfg.PptPath);
                if (!fi.Exists) continue;
                long currentSize = fi.Length;
                Console.WriteLine($"   PPTX size: {currentSize / 1024:N0} KB (elapsed {sw.Elapsed.TotalSeconds:F0}s)");
                if (currentSize == lastSize && currentSize > 0)
                {
                    stableCount++;
                    if (stableCount >= stableThreshold)
                    {
                        Console.WriteLine("> Recording embed finalized (file size stable).");
                        return;
                    }
                }
                else { stableCount = 0; }
                lastSize = currentSize;
            }
            catch { }
        }
        Console.WriteLine("[warn] Timed out waiting for recording embed — proceeding with save anyway.");
    }

    // ── Private helpers ────────────────────────────────────────────────────

    private bool CheckPptRecordingAvailable()
    {
        try
        {
            if (_ppt == null) return false;
            var enabled = _ppt.CommandBars.GetEnabledMso("ScreenRecording");
            Console.WriteLine($"> ScreenRecording command enabled: {enabled}");
            return enabled;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] GetEnabledMso('ScreenRecording') failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private void StartFfmpegFallback()
    {
        Console.WriteLine("> PPT Screen Recording unavailable — falling back to FFmpeg...");
        var videoPath = Path.Combine(_cfg.MediaDir, $"recording_{_cfg.RunId}.mp4");
        _ffmpegProc = StartFfmpegRecording(videoPath, _cfg.FfmpegFramerate);
        _usedPptRecording = false;
    }

    private async Task StartPptRecordingAsync()
    {
        Console.WriteLine("> Bringing PowerPoint to foreground for title slide...");
        NativeMethods.FocusWindow(_ppt!.HWND);
        await Task.Delay(1000);

        Console.WriteLine("> Triggering PowerPoint Screen Recording...");
        try
        {
            _pres!.Windows[1].ViewType = PowerPoint.PpViewType.ppViewNormal;
            _pres.Slides[1].Select();
            _pres.Windows[1].Activate();
            await Task.Delay(1500);

            const int maxRetries = 3;
            Exception? lastEx = null;
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    NativeMethods.FocusWindow(_ppt.HWND);
                    await Task.Delay(500);
                    _ppt.CommandBars.ExecuteMso("ScreenRecording");
                    lastEx = null;
                    break;
                }
                catch (Exception ex) when (ex is COMException or ArgumentException)
                {
                    lastEx = ex;
                    Console.WriteLine($"[warn] Screen recording attempt {attempt}/{maxRetries} failed: {ex.Message}");
                    await Task.Delay(2000);
                }
            }
            if (lastEx != null) throw lastEx;

            await Task.Delay(3000);
            int screenWidth = NativeMethods.GetScreenWidth();
            int screenHeight = NativeMethods.GetScreenHeight();
            InputSimulator.MouseDrag(0, 0, screenWidth - 1, screenHeight - 1);
            await Task.Delay(2000);
            InputSimulator.SendWinShift('R');
            await Task.Delay(3000);
            Console.WriteLine("> ✔ Recording started (PPT) — full screen selected.");
            NativeMethods.FocusWindow(_ppt.HWND);
            await Task.Delay(4000);
            _usedPptRecording = true;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            await Console.Error.WriteLineAsync($"[warn] PPT recording failed: {ex.Message}");
            await Console.Error.WriteLineAsync("> Falling back to FFmpeg...");
            NativeMethods.RestoreConsole();
            StartFfmpegFallback();
        }
    }

    // ── FFmpeg helpers ─────────────────────────────────────────────────────

    private static Process? StartFfmpegRecording(string outputPath, int fps)
    {
        try
        {
            var ffmpegPath = FindFfmpeg();
            if (ffmpegPath == null) { Console.WriteLine("[warn] ffmpeg not found. Recording skipped."); return null; }
            if (NativeMethods.GetScreenWidth() <= 0 || NativeMethods.GetScreenHeight() <= 0)
            { Console.WriteLine("[warn] No desktop session. FFmpeg skipped."); return null; }

            var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = $"-y -f gdigrab -framerate {fps} -i desktop "
                              + $"-c:v libx264 -preset ultrafast -pix_fmt yuv420p "
                              + $"\"{outputPath}\"",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            _ = Task.Run(() => { try { proc.StandardError.ReadToEnd(); } catch { } });
            Thread.Sleep(3000);
            if (proc.HasExited) { Console.WriteLine($"[warn] FFmpeg exited immediately ({proc.ExitCode})."); proc.Dispose(); return null; }
            Console.WriteLine($"> ✔ FFmpeg recording started: {outputPath}");
            return proc;
        }
        catch (Exception ex) { Console.WriteLine($"[warn] Failed to start FFmpeg: {ex.Message}"); return null; }
    }

    private static async Task StopFfmpegRecordingAsync(Process ffmpeg, int timeoutMs)
    {
        try
        {
            await ffmpeg.StandardInput.WriteLineAsync("q");
            await ffmpeg.StandardInput.FlushAsync();
            ffmpeg.StandardInput.Close();
            var cts = new CancellationTokenSource(timeoutMs);
            try { await ffmpeg.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { Console.WriteLine("[warn] FFmpeg timeout; killing."); ffmpeg.Kill(entireProcessTree: true); }
            Console.WriteLine($"> ✔ FFmpeg stopped (exit: {ffmpeg.ExitCode}).");
        }
        catch (Exception ex) { Console.WriteLine($"[warn] Error stopping FFmpeg: {ex.Message}"); }
        finally { ffmpeg.Dispose(); }
    }

    private static string? FindFfmpeg()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(bundled)) return bundled;
        foreach (var dir in Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? [])
        { var c = Path.Combine(dir, "ffmpeg.exe"); if (File.Exists(c)) return c; }
        string[] common = [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin", "ffmpeg.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ffmpeg", "bin", "ffmpeg.exe")
        ];
        return common.FirstOrDefault(File.Exists);
    }

    // ── Export embedded video ───────────────────────────────────────────────

    private static void ExportPptRecordingToFile(PowerPoint.Presentation pres, string outputPath)
    {
        try
        {
            var pptxPath = pres.FullName;
            if (!File.Exists(pptxPath)) { Console.WriteLine("[warn] PPTX not found."); return; }
            var tempZip = Path.Combine(Path.GetTempPath(), $"pptx_{Guid.NewGuid():N}.zip");
            File.Copy(pptxPath, tempZip, overwrite: true);
            try
            {
                using var archive = System.IO.Compression.ZipFile.OpenRead(tempZip);
                var videoExts = new[] { ".mp4", ".m4v", ".wmv", ".mpeg", ".mpg", ".avi" };
                var mediaEntries = archive.Entries
                    .Where(e => e.FullName.StartsWith("ppt/media/", StringComparison.OrdinalIgnoreCase)
                             && videoExts.Any(ext => e.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(e => e.Length).ToList();
                Console.WriteLine($"   Found {mediaEntries.Count} embedded video(s):");
                foreach (var entry in mediaEntries) Console.WriteLine($"     • {entry.FullName} ({entry.Length / 1024:N0} KB)");
                var mediaEntry = mediaEntries.FirstOrDefault();
                if (mediaEntry == null) { Console.WriteLine("[warn] No embedded video found."); return; }
                if (mediaEntry.Length < 1024) Console.WriteLine($"[warn] Video only {mediaEntry.Length} bytes.");
                // Use the embedded video's actual extension so the file can be opened
                var embeddedExt = Path.GetExtension(mediaEntry.Name);
                var actualOutput = Path.ChangeExtension(outputPath, embeddedExt);
                using var entryStream = mediaEntry.Open();
                using var fileStream = File.Create(actualOutput);
                entryStream.CopyTo(fileStream);
                Console.WriteLine($"> ✔ Video exported: {actualOutput} ({new FileInfo(actualOutput).Length / 1024:N0} KB)");
                if (embeddedExt.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
                    embeddedExt.Equals(".m4v", StringComparison.OrdinalIgnoreCase))
                    ValidateMp4Header(actualOutput);
            }
            finally { try { File.Delete(tempZip); } catch { } }
        }
        catch (Exception ex) { Console.WriteLine($"[warn] Export failed: {ex.Message}"); }
    }

    private static void ValidateMp4Header(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            if (fs.Length < 8) { Console.WriteLine("[warn] Video too small."); return; }
            Span<byte> header = stackalloc byte[8];
            fs.ReadExactly(header);
            bool hasFtyp = header[4] == (byte)'f' && header[5] == (byte)'t' && header[6] == (byte)'y' && header[7] == (byte)'p';
            if (hasFtyp) Console.WriteLine("> ✔ MP4 header valid (ftyp).");
            else Console.WriteLine($"[warn] MP4 header invalid: 0x{header[4]:X2}{header[5]:X2}{header[6]:X2}{header[7]:X2}");
        }
        catch (Exception ex) { Console.WriteLine($"[warn] MP4 validate failed: {ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_ffmpegProc != null)
        {
            try
            {
                if (!_ffmpegProc.HasExited)
                {
                    try { _ffmpegProc.StandardInput.WriteLine("q"); _ffmpegProc.StandardInput.Flush(); }
                    catch { }
                    if (!_ffmpegProc.WaitForExit(5000))
                        _ffmpegProc.Kill(entireProcessTree: true);
                }
            }
            catch { }
            _ffmpegProc.Dispose();
            _ffmpegProc = null;
        }
    }

    /// <summary>
    /// Stops recording without saving. Used by rollback on error.
    /// </summary>
    public async Task StopRecordingNoSaveAsync()
    {
        if (_ffmpegProc != null)
        {
            Console.WriteLine("> Stopping FFmpeg recording (error cleanup)...");
            await StopFfmpegRecordingAsync(_ffmpegProc, _cfg.FfmpegStopTimeoutSeconds * 1000);
            _ffmpegProc = null;
        }
        else if (_ppt != null && _usedPptRecording)
        {
            try
            {
                NativeMethods.FocusWindow(_ppt.HWND);
                await Task.Delay(500);
                InputSimulator.SendWinShift('Q');
                await Task.Delay(3000);
            }
            catch { }
        }
    }

    /// <summary>
    /// Closes the presentation and quits PowerPoint without saving.
    /// Used on failure to clean up PPT completely.
    /// </summary>
    public async Task ClosePresentationAsync()
    {
        if (_pres != null)
        {
            try { _pres.Close(); }
            catch (Exception ex) { Console.WriteLine($"[warn] Presentation already closed: {ex.Message}"); }
            _pres = null;
        }
        if (_ppt != null)
        {
            try
            {
                _ppt.Quit();
                Console.WriteLine("> PowerPoint closed (no save on failure).");
            }
            catch (Exception ex) { Console.WriteLine($"[warn] Error closing PowerPoint: {ex.Message}"); }
            _ppt = null;
        }
        await Task.Delay(500);
    }
}