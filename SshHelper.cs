using System.Diagnostics;
using System.Text;

namespace WitnessBuild;

/// <summary>
/// Shared SSH/SCP helpers used by pre-flight checks, post-build scripts, and artifact deployment.
/// </summary>
static class SshHelper
{
    /// <summary>
    /// Runs an SSH command on the configured Linux host. Returns (exitCode, stdout, stderr).
    /// </summary>
    public static async Task<(int code, string stdout, string stderr)> RunSshAsync(Settings cfg, string cmd)
    {
        var args = $"-i \"{cfg.LinuxKeyPath}\" -o StrictHostKeyChecking=accept-new -o BatchMode=yes " +
                   $"{cfg.LinuxUser}@{cfg.LinuxHost} \"{cmd.Replace("\"", "\\\"")}\"";
        return await RunProcessAsync(cfg.SshPath, args);
    }

    /// <summary>
    /// Copies a local file to the remote host via SCP.
    /// </summary>
    public static async Task<(int code, string stdout, string stderr)> RunScpAsync(
        Settings cfg, string localPath, string remotePath, int timeoutMs = 120_000)
    {
        var args = $"-i \"{cfg.LinuxKeyPath}\" -o StrictHostKeyChecking=accept-new -o BatchMode=yes " +
                   $"\"{localPath}\" \"{cfg.LinuxUser}@{cfg.LinuxHost}:{remotePath}\"";
        return await RunProcessAsync(cfg.ScpPath, args, timeoutMs);
    }

    /// <summary>
    /// Copies a remote directory recursively to a local path via SCP.
    /// </summary>
    public static async Task<(int code, string stdout, string stderr)> RunScpRecursiveDownloadAsync(
        Settings cfg, string remotePath, string localDir, int timeoutMs = 600_000)
    {
        var args = $"-r -i \"{cfg.LinuxKeyPath}\" -o StrictHostKeyChecking=accept-new -o BatchMode=yes " +
                   $"\"{cfg.LinuxUser}@{cfg.LinuxHost}:{remotePath}\" \"{localDir}\"";
        return await RunProcessAsync(cfg.ScpPath, args, timeoutMs);
    }

    /// <summary>
    /// Downloads a single remote file to a local path via SCP.
    /// </summary>
    public static async Task<(int code, string stdout, string stderr)> RunScpDownloadAsync(
        Settings cfg, string remotePath, string localPath, int timeoutMs = 120_000)
    {
        var args = $"-i \"{cfg.LinuxKeyPath}\" -o StrictHostKeyChecking=accept-new -o BatchMode=yes " +
                   $"\"{cfg.LinuxUser}@{cfg.LinuxHost}:{remotePath}\" \"{localPath}\"";
        return await RunProcessAsync(cfg.ScpPath, args, timeoutMs);
    }

    /// <summary>
    /// Runs a process and captures stdout/stderr asynchronously.
    /// </summary>
    public static async Task<(int code, string stdout, string stderr)> RunProcessAsync(
        string fileName, string arguments, int timeoutMs = 120_000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        var p = new Process { StartInfo = psi };
        var so = new StringBuilder();
        var se = new StringBuilder();
        var tcs = new TaskCompletionSource<int>();

        p.OutputDataReceived += (_, e) => { if (e.Data != null) so.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) se.AppendLine(e.Data); };
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => tcs.TrySetResult(p.ExitCode);

        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        if (completed != tcs.Task)
        {
            try { p.Kill(entireProcessTree: true); } catch { /* best effort */ }
            p.Dispose();
            return (-1, so.ToString(), "Process timed out");
        }

        var code = await tcs.Task;
        p.Dispose();
        return (code, so.ToString(), se.ToString());
    }
}