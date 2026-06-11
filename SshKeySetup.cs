using System.Diagnostics;
using System.Text;

namespace WitnessBuild;

/// <summary>
/// Automates SSH key generation and deployment to a remote Linux host.
/// Uses Git Bash if available, falls back to Windows OpenSSH.
/// </summary>
static class SshKeySetup
{
    private static readonly string? GitBashPath = FindGitBash();

    /// <summary>
    /// Runs a single command in Git Bash and returns the exit code, stdout, and stderr.
    /// </summary>
    private static async Task<(int code, string stdout, string stderr)> RunBashAsync(string command)
    {
        if (GitBashPath is null)
            return (-1, "", "Git Bash not found");

        var psi = new ProcessStartInfo
        {
            FileName = GitBashPath,
            Arguments = $"--login -c \"{command.Replace("\"", "\\\"")}\"",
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

        var code = await tcs.Task;
        p.Dispose();
        return (code, so.ToString().Trim(), se.ToString().Trim());
    }

    /// <summary>
    /// Runs a Windows command (e.g. ssh, ssh-keygen) and returns exit code, stdout, stderr.
    /// </summary>
    private static async Task<(int code, string stdout, string stderr)> RunWindowsAsync(
        string fileName, string arguments, bool interactive = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = interactive,
            RedirectStandardOutput = !interactive,
            RedirectStandardError = !interactive,
            CreateNoWindow = !interactive
        };

        var p = new Process { StartInfo = psi };

        if (interactive)
        {
            p.Start();
            await p.WaitForExitAsync();
            return (p.ExitCode, "", "");
        }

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

        var code = await tcs.Task;
        p.Dispose();
        return (code, so.ToString().Trim(), se.ToString().Trim());
    }

    /// <summary>
    /// Quick connectivity test using an existing key — no generation or deployment.
    /// Works with both Git Bash and Windows OpenSSH.
    /// </summary>
    public static async Task<bool> VerifyConnectionAsync(string host, string user, string keyPath)
    {
        if (GitBashPath is not null)
        {
            var (_, bashKeyPath, _) = await RunBashAsync($"cygpath '{keyPath.Replace("'", "'\\''")}'");
            if (string.IsNullOrWhiteSpace(bashKeyPath))
                bashKeyPath = keyPath;

            var (code, stdout, _) = await RunBashAsync(
                $"ssh -i '{bashKeyPath}' -o StrictHostKeyChecking=accept-new -o BatchMode=yes -o ConnectTimeout=10 {user}@{host} 'echo CONNECTION_OK' 2>&1");

            return code == 0 && stdout.Contains("CONNECTION_OK");
        }

        // Fallback: use Windows OpenSSH
        var (wCode, wOut, _) = await RunWindowsAsync("ssh",
            $"-i \"{keyPath}\" -o StrictHostKeyChecking=accept-new -o BatchMode=yes -o ConnectTimeout=10 {user}@{host} \"echo CONNECTION_OK\"");

        return wCode == 0 && wOut.Contains("CONNECTION_OK");
    }

    /// <summary>
    /// Checks if an SSH key already exists, generates one if not, copies it to the remote host,
    /// and returns the key path suitable for appsettings.json.
    /// </summary>
    public static async Task<string?> EnsureSshKeyAsync(string host, string user)
    {
        var sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var windowsKeyPath = Path.Combine(sshDir, "id_ed25519");

        Console.WriteLine($"> [SSH Setup] SSH directory: {sshDir}");

        if (!Directory.Exists(sshDir))
        {
            Console.WriteLine("> [SSH Setup] Creating .ssh directory...");
            Directory.CreateDirectory(sshDir);
        }

        // Step 1: Check if a key already exists
        Console.WriteLine("> [SSH Setup] Checking for existing SSH key...");
        if (File.Exists(windowsKeyPath))
        {
            Console.WriteLine($"> [SSH Setup] ✔ Existing key found: {windowsKeyPath}");
        }
        else
        {
            // Step 2: Generate a new key
            Console.WriteLine("> [SSH Setup] No key found. Generating ed25519 key...");

            if (GitBashPath is not null)
            {
                var (genCode, _, genErr) = await RunBashAsync(
                    "ssh-keygen -t ed25519 -f ~/.ssh/id_ed25519 -N '' -q");
                if (genCode != 0)
                {
                    Console.Error.WriteLine($"✖ [SSH Setup] Key generation failed (Git Bash): {genErr}");
                    return null;
                }
            }
            else
            {
                var (genCode, _, genErr) = await RunWindowsAsync("ssh-keygen",
                    $"-t ed25519 -f \"{windowsKeyPath}\" -N \"\" -q");
                if (genCode != 0)
                {
                    Console.Error.WriteLine($"✖ [SSH Setup] Key generation failed (Windows): {genErr}");
                    return null;
                }
            }

            if (!File.Exists(windowsKeyPath))
            {
                if (GitBashPath is not null)
                {
                    var (_, resolved, _) = await RunBashAsync("cygpath -w ~/.ssh/id_ed25519");
                    if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                        windowsKeyPath = resolved;
                }

                if (!File.Exists(windowsKeyPath))
                {
                    Console.Error.WriteLine("✖ [SSH Setup] Key file not found after generation.");
                    return null;
                }
            }

            Console.WriteLine($"> [SSH Setup] ✔ Key generated: {windowsKeyPath}");
        }

        // Step 3: Test if we can already connect
        Console.WriteLine($"> [SSH Setup] Testing connection to {user}@{host}...");
        var connected = await VerifyConnectionAsync(host, user, windowsKeyPath);

        if (connected)
        {
            Console.WriteLine("> [SSH Setup] ✔ Connection successful (key already authorized).");
            return windowsKeyPath;
        }

        // Step 4: Deploy the public key to the remote host
        Console.WriteLine($"> [SSH Setup] Key not yet authorized. Deploying public key to {user}@{host}...");
        Console.WriteLine("> [SSH Setup] ⚠ You will be prompted for the remote password.");

        bool copySuccess;
        if (GitBashPath is not null)
        {
            var (copyCode, _, _) = await RunWindowsAsync(GitBashPath,
                $"--login -c \"ssh-copy-id -i ~/.ssh/id_ed25519 -o StrictHostKeyChecking=accept-new {user}@{host}\"",
                interactive: true);
            copySuccess = copyCode == 0;
        }
        else
        {
            var pubKeyPath = windowsKeyPath + ".pub";
            if (!File.Exists(pubKeyPath))
            {
                Console.Error.WriteLine("✖ [SSH Setup] Public key file not found.");
                return null;
            }

            Console.WriteLine("> [SSH Setup] Copying public key using Windows SSH...");
            var pubKey = (await File.ReadAllTextAsync(pubKeyPath)).Trim();
            var (copyCode, _, _) = await RunWindowsAsync("cmd.exe",
                $"/c echo {pubKey} | ssh -o StrictHostKeyChecking=accept-new {user}@{host} " +
                "\"mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys && chmod 600 ~/.ssh/authorized_keys\"",
                interactive: true);
            copySuccess = copyCode == 0;
        }

        if (!copySuccess)
        {
            Console.Error.WriteLine("✖ [SSH Setup] Key deployment failed.");
            return null;
        }

        // Step 5: Verify the connection now works
        Console.WriteLine("> [SSH Setup] Verifying connection after key deployment...");
        var verified = await VerifyConnectionAsync(host, user, windowsKeyPath);

        if (verified)
        {
            Console.WriteLine("> [SSH Setup] ✔ Connection verified successfully.");
            return windowsKeyPath;
        }

        Console.Error.WriteLine("✖ [SSH Setup] Connection still failing after key deployment.");
        return null;
    }

    /// <summary>
    /// Locates git-bash.exe on the system.
    /// </summary>
    private static string? FindGitBash()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "bin", "bash.exe"),
            @"C:\Program Files\Git\bin\bash.exe",
            @"C:\Program Files (x86)\Git\bin\bash.exe"
        ];

        var pathDirs = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? [];
        foreach (var dir in pathDirs)
        {
            var candidate = Path.Combine(dir, "bash.exe");
            if (File.Exists(candidate) && dir.Contains("Git", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return candidates.FirstOrDefault(File.Exists);
    }
}