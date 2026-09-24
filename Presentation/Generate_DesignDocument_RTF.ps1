# =============================================================================
#  Generate WitnessBuild_Design_Document.rtf  (opens in Word natively)
#  Output: Presentation\WitnessBuild_Design_Document.rtf
#  No Word/Office required to generate; pure file write.
# =============================================================================
$ErrorActionPreference = 'Stop'

$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$outFile = Join-Path $here 'WitnessBuild_Design_Document.rtf'

$rtf = New-Object System.Text.StringBuilder

function RtfEscape([string]$t) {
    if ($null -eq $t) { return '' }
    $t = $t.Replace('\','\\').Replace('{','\{').Replace('}','\}')
    # convert non-ASCII to \uNNNN? form
    $sb = New-Object System.Text.StringBuilder
    foreach ($c in $t.ToCharArray()) {
        $code = [int]$c
        if ($code -gt 127) { [void]$sb.Append("\u$code"+'?') }
        else               { [void]$sb.Append($c) }
    }
    return $sb.ToString()
}

function H1([string]$t)  { [void]$rtf.AppendLine('\pard\sa120\keepn\f0\fs36\b ' + (RtfEscape $t) + '\par\b0\fs22 ') }
function H2([string]$t)  { [void]$rtf.AppendLine('\pard\sa100\keepn\f0\fs28\b ' + (RtfEscape $t) + '\par\b0\fs22 ') }
function H3([string]$t)  { [void]$rtf.AppendLine('\pard\sa80\keepn\f0\fs24\b '  + (RtfEscape $t) + '\par\b0\fs22 ') }
function P ([string]$t)  { [void]$rtf.AppendLine('\pard\sa80\f0\fs22 '          + (RtfEscape $t) + '\par ') }
function I ([string]$t)  { [void]$rtf.AppendLine('\pard\sa80\f0\fs22\i '        + (RtfEscape $t) + '\par\i0 ') }
function Bullets([string[]]$items) {
    foreach ($item in $items) {
        [void]$rtf.AppendLine('\pard\fi-360\li720\sa40\f0\fs22\bullet\tab ' + (RtfEscape $item) + '\par ')
    }
    [void]$rtf.AppendLine('\pard\sa80\f0\fs22 ')
}
function Code([string]$txt) {
    foreach ($line in ($txt -split "`n")) {
        [void]$rtf.AppendLine('\pard\sa0\f1\fs18 ' + (RtfEscape ($line.TrimEnd())) + '\par ')
    }
    [void]$rtf.AppendLine('\pard\sa80\f0\fs22 ')
}
function Tbl([string[]]$headers, [object[][]]$rows) {
    $cols = $headers.Count
    $widthPerCol = [int](9000 / $cols)   # twips
    function Row([string[]]$cells, [bool]$header) {
        $line = '\trowd\trgaph108\trleft0'
        for ($i = 0; $i -lt $cells.Count; $i++) {
            $right = $widthPerCol * ($i + 1)
            $line += '\clbrdrt\brdrs\brdrw10\clbrdrl\brdrs\brdrw10\clbrdrb\brdrs\brdrw10\clbrdrr\brdrs\brdrw10'
            if ($header) { $line += '\clcbpat15' }   # shading for header
            $line += "\cellx$right"
        }
        [void]$rtf.AppendLine($line)
        foreach ($c in $cells) {
            $cellStyle = if ($header) { '\b\f0\fs20 ' } else { '\f0\fs20 ' }
            [void]$rtf.AppendLine('\pard\intbl' + $cellStyle + (RtfEscape "$c") + '\b0\cell ')
        }
        [void]$rtf.AppendLine('\row ')
    }
    Row $headers $true
    foreach ($r in $rows) { Row ([string[]]$r) $false }
    [void]$rtf.AppendLine('\pard\sa120\f0\fs22 ')
}

# ---------- RTF header ----------
[void]$rtf.AppendLine('{\rtf1\ansi\ansicpg1252\deff0\nouicompat\deflang1033')
[void]$rtf.AppendLine('{\fonttbl{\f0\fnil\fcharset0 Calibri;}{\f1\fmodern\fcharset0 Consolas;}}')
[void]$rtf.AppendLine('{\colortbl ;\red128\green128\blue128;}')
[void]$rtf.AppendLine('{\stylesheet{\s0\f0\fs22 Normal;}}')
[void]$rtf.AppendLine('\viewkind4\uc1\paperw12240\paperh15840\margl1080\margr1080\margt900\margb900')

# ---------- Cover ----------
[void]$rtf.AppendLine('\pard\qc\sa200\f0\fs56\b WitnessBuild\par')
[void]$rtf.AppendLine('\pard\qc\sa120\f0\fs36\b Design Document\par\b0')
[void]$rtf.AppendLine('\pard\qc\sa120\f0\fs24\i Automated Witness Build Evidence Collection for IGT ACEREST 3.0\par\i0')
[void]$rtf.AppendLine('\pard\qc\sa400\f0\fs22 Version 1.0   |   April 2026\par')
[void]$rtf.AppendLine('\page')

# ============== 1. Executive Summary ==============
H1 '1. Executive Summary'
P 'WitnessBuild is a .NET 8 Windows Forms application that automates the witness build evidence collection process for IGT ACEREST 3.0 releases. It replaces a manual, error-prone, multi-tool workflow (PowerPoint slide capture, Jenkins triggering, SSH terminal commands, manual hashing, manual packaging) with a single, repeatable, screen-recorded pipeline.'
P 'The application orchestrates five sequential stages and produces a tamper-evident evidence bundle (recorded video, build artifacts, console transcript, SHA-256 hashes, manifest) inside a timestamped run folder.'

H2 '1.1 Goals'
Bullets @(
    'Reduce witness build effort from ~2 hours of manual work to a single button click.',
    'Produce auditable, reproducible evidence (no manual screenshot stitching).',
    'Eliminate human transcription errors in console output.',
    'Provide cryptographic proof (SHA-256) that delivered binaries match recorded ones.',
    'Keep the dependency footprint minimal (4 NuGet packages, no heavy frameworks).'
)

H2 '1.2 Non-Goals'
Bullets @(
    'Replacing Jenkins, SSH, or PowerPoint themselves. WitnessBuild orchestrates them.',
    'Cross-platform support. Windows-only by design (PowerPoint COM, WinForms).',
    'Long-term archival of run artifacts. Out of scope; user manages disk.'
)

# ============== 2. System Overview ==============
H1 '2. System Overview'

H2 '2.1 Technology Stack'
Tbl @('Property','Value') @(
    @('Framework',         '.NET 8 (net8.0-windows10.0.19041.0), WinForms'),
    @('Language',           'C# 12'),
    @('Build Tool',         'Visual Studio 2022 MSBuild (COM Interop)'),
    @('UI',                 'Windows Forms (single SettingsForm with 5 tabs)'),
    @('Office Automation',  'Microsoft.Office.Interop.PowerPoint COM'),
    @('Remote Execution',   'SSH/SCP via OpenSSH process invocation'),
    @('Jenkins',            'REST API + Crumb-issuer authentication'),
    @('Configuration',      'appsettings.json + Microsoft.Extensions.Configuration'),
    @('AI (optional)',      'AiService.cs supporting 6 providers (Ollama / OpenAI / Azure / AWS Bedrock / GitHub Copilot / None)'),
    @('NuGet packages',     '4 (Microsoft.Extensions.Configuration family only)')
)

H2 '2.2 Operating Environment'
Bullets @(
    'Operator workstation: Windows 10 build 19041+, x64.',
    'Microsoft Office (PowerPoint) installed for COM automation.',
    'OpenSSH client on PATH (built into Windows 10/11).',
    'Network access to Jenkins controller and Linux build host.',
    'Linux build host: RHEL 9.6, root SSH access via key (~/.ssh/id_ed25519).'
)

# ============== 3. Pipeline Architecture ==============
H1 '3. Pipeline Architecture'
P 'The pipeline runs as five sequential stages. Failure in any stage triggers RollbackManager which closes PowerPoint, stops the recorder, terminates SSH sessions, and marks the run folder as failed.'

H2 '3.1 Stage Map'
Tbl @('#','Stage','Purpose') @(
    @('1','Stage1_PreFlightChecker',   'Validate directories, Jenkins reachability, SSH key presence, Linux host connectivity. Download last-good artifact for diff.'),
    @('2','Stage2_PresentationManager','Open PowerPoint, create title slide, start Office screen recording.'),
    @('3','Stage3_JenkinsBuildRunner', 'Trigger Jenkins job, monitor queue + build, capture console in browser, download artifacts.'),
    @('4','Stage4_ConsoleScriptRunner','Push generated witness scripts to Linux, run them in a maximized visible terminal with typewriter effect, verify SHA-1 of each pushed file.'),
    @('5','Stage5_EvidenceWriter',     'Add Thank-You slide, stop recording, hash all artifacts (SHA-256), write manifest.json into run folder.')
)

H2 '3.2 Run Folder Layout'
Code @'
sysdev/
  runs/
    2026_04_29__15_30_12/
      WitnessBuild.pptx
      Recording.mp4
      console_transcript.txt
      artifacts/
        make-acerest-papush.sh
        ...
      hashes.sha256
      manifest.json
'@

# ============== 4. UI Design ==============
H1 '4. UI Design (Settings Form)'
P 'The application is a single dialog (SettingsForm.cs) maximized on launch, with five tabs. The form auto-saves to appsettings.json on every change. The bottom button bar has Save Settings and Cancel; the SSH/Run tab also hosts the primary Run on Linux button.'

H2 '4.1 Tab Inventory'
Tbl @('#','Tab','Primary Fields') @(
    @('0','Jenkins / General','Jenkins URL, credentials, recursive job picker, branch picker, sysdev_dir, recording dir.'),
    @('1','PPT Slides',        'Slide titles/subtitles, theme, font, colors, slide-show timing spinners, build timeout.'),
    @('2','SSH / Run Pipeline','Host, user, SSH key path, remote dest dir, Test SSH, Run on Linux button, generated script preview.'),
    @('3','File Copy',         '3-stage copy wizard: Configure source/dest, Discover services, Execute SCP/local copy.'),
    @('4','AI Agent',          'LLM provider config, Test connection, Setup guide, Ask AI chatbot.')
)

# ============== 5. Functional Components ==============
H1 '5. Functional Components'

H2 '5.1 Recording'
Bullets @(
    'Uses Office Insert > Screen Recording feature via PowerPoint COM + simulated input.',
    'Records the full primary display in MP4.',
    'Recording starts after the title slide is shown and stops just before the Thank-You slide.',
    'InputSimulator.cs sends Win+Shift+R, then the Stop combination via SendInput P/Invoke.'
)

H2 '5.2 Jenkins Integration'
Bullets @(
    'JenkinsClient.cs uses HttpClient with cookie container for session.',
    'Fetches Crumb from /crumbIssuer/api/json before mutating calls.',
    'Recursively walks /api/json?tree=jobs[name,url,jobs[...]] for nested folders.',
    'Triggers via /buildWithParameters or /build endpoint, polls /lastBuild/api/json until completion.',
    'Downloads artifacts using /lastSuccessfulBuild/artifact/<path> URLs.',
    'Console capture: opens /console URL in default browser for live tailing during recording.'
)

H2 '5.3 SSH / SCP Layer'
Bullets @(
    'SshHelper.cs wraps ssh.exe and scp.exe via System.Diagnostics.Process.',
    'Default 120 s timeout per process; configurable per-call.',
    'Authenticated via SSH key (~/.ssh/id_ed25519); key auto-detected by SettingsLoader.',
    'Bash strings escaped via EscapeBashString; only the single-quote case is special.',
    'Visible terminal launch pattern: write a .bat that runs ssh ... "bash <remote-path>", then cmd.exe /c start /max /wait on the bat.'
)

H2 '5.4 Witness Script Generation'
Bullets @(
    'ScriptBuilder.DiscoverRemoteServicesAsync() walks the remote push folder for Image/ and Src/ children.',
    'ScriptBuilder.GenerateDiscoveredScript() emits flat, explicit per-service commands (no loops, no functions).',
    'PaPush lines are emitted as comments: they have already executed and must not re-run.',
    'Each artifact gets its own witness file: Scripts/witness_<artifactName>.sh.',
    'Generated scripts are tracked in witness_scripts.json with SHA-256 (WitnessScriptTracker.cs).',
    'Smart fallback: when regex and script parsing cannot resolve the push folder, AiService.FindPushFolderAsync() infers it from a raw ls -R remote listing (best-effort; falls back to manual SSH expansion).'
)

H2 '5.5 Typewriter Display Effect'
P 'The runner wrapper prints each command character-by-character before executing it, so the screen recording shows the operator typing. Implementation uses bash:'
Code @'
echo "cmd" | while IFS= read -r -n1 c; do
  printf "%s" "$c"
  sleep 0.02
done
echo
cmd
'@
Bullets @(
    '20 ms per character (was 40 ms; adjusted for tighter pacing).',
    '1 second pause after typing, 2 seconds after execution.',
    'Hard-stops on $? != 0 so failures are recorded faithfully.'
)

H2 '5.6 Evidence and Hashing'
Bullets @(
    'Stage5_EvidenceWriter computes SHA-256 of every artifact file.',
    'manifest.json records: timestamp, Jenkins job, build number, branch, host, files[], hashes[], operator name.',
    'Witness script SHA-1 is verified against the remote copy (sha1sum) immediately after upload.'
)

H2 '5.7 AI Agent (Optional)'
P 'AiService.cs provides advisory-only LLM access. Six providers selectable from the AI Agent tab; zero new NuGet packages added. The agent never modifies files or executes commands. A smart push-folder fallback (FindPushFolderAsync) additionally lets the LLM locate the correct push folder from a raw ls -R remote listing when regex and script parsing fail; it is a best-effort helper, not a separate agent.'
Tbl @('Provider','Auth','Notes') @(
    @('None',          'n/a',                'AI features disabled.'),
    @('Ollama',        'none (local)',       'Hits http://localhost:11434/api/chat.'),
    @('OpenAI',        'API key',            'Standard /v1/chat/completions endpoint.'),
    @('Azure OpenAI',  'API key + endpoint', 'Azure-specific deployment URL.'),
    @('AWS Bedrock',   'AccessKey + Secret', 'Manual SigV4 signing in code (no AWS SDK).'),
    @('GitHub Copilot','Token',              'Copilot inference endpoint.')
)

# ============== 6. Configuration ==============
H1 '6. Configuration'
P 'All operational parameters live in appsettings.json. The file is auto-saved by SettingsLoader.cs whenever the SettingsForm modifies a property. Keys map 1:1 onto Settings.cs properties.'

H2 '6.1 Key Sections'
Tbl @('Section','Purpose') @(
    @('Jenkins',   'URL, user, token, job path, branch.'),
    @('Powerpoint','Slide titles/subtitles, theme, fonts, colors, timing, recording dir.'),
    @('Ssh',       'Host, user, key path, remote dest dir.'),
    @('FileCopy',  'Source roots, destination root, services list.'),
    @('Ai',        'Provider, endpoint, model, API key, agent prompts.')
)

# ============== 7. Error Handling ==============
H1 '7. Error Handling and Rollback'
Bullets @(
    'Every stage is wrapped in try/catch that funnels to RollbackManager.cs.',
    'Rollback closes any open PowerPoint via COM Quit(), terminates the recording process, kills SSH child processes, and marks the run folder with a FAILED.txt sentinel.',
    'Pre-flight failures abort before recording starts (no partial evidence produced).',
    'Network and SSH timeouts use the 120 s default; long-running steps override per-call.'
)

# ============== 8. Distribution ==============
H1 '8. Distribution and Build'

H2 '8.1 Building the EXE'
P 'Use Visual Studio 2022 MSBuild. dotnet build fails with MSB4803 because of the PowerPoint COM Interop reference. The Build_and_Package.bat script wraps the full sequence.'
Code @'
:: Path
set MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe

:: Clean obj cache to avoid RID-pinned restore state
rmdir /s /q obj

:: Restore + Build with empty RuntimeIdentifier (framework-dependent)
"%MSBUILD%" WitnessBuild.csproj /t:Restore /p:Configuration=Debug /p:RuntimeIdentifier= /v:minimal
"%MSBUILD%" WitnessBuild.csproj /t:Build   /p:Configuration=Debug /p:RuntimeIdentifier= /v:minimal
'@
P 'Output: bin\Debug\net8.0-windows10.0.19041.0\WitnessBuild.exe'

H2 '8.2 Packaging for a Tester'
P 'Run Build_and_Package.bat at the repo root. It builds, stages a clean folder under publish\WitnessBuild_for_test\, drops a READ_ME_FIRST.txt and the Install_and_Run.bat launcher, and zips the lot.'

H2 '8.3 Tester Onboarding'
P 'The tester unzips and double-clicks Install_and_Run.bat. The launcher detects whether .NET 8 Desktop Runtime is installed; if missing, it prompts for consent and downloads the official Microsoft installer (https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe) before launching WitnessBuild.exe.'

# ============== 9. File Reference ==============
H1 '9. File Reference'

H2 '9.1 Top-Level'
Tbl @('File','Purpose') @(
    @('Program.cs',             'Entry point; runs MainAsync orchestrating the 5 stages.'),
    @('Settings.cs',            'Strongly-typed configuration POCO.'),
    @('SettingsLoader.cs',      'Load/save appsettings.json; auto-detects SSH keys.'),
    @('AiService.cs',           'LLM client for 6 providers.'),
    @('SshHelper.cs',           'SSH/SCP process wrapper (RunSshAsync, RunScpAsync).'),
    @('SshKeySetup.cs',         'First-run SSH key generation / push helper.'),
    @('JenkinsClient.cs',       'Jenkins REST/crumb client.'),
    @('PresentationManager.cs', 'PowerPoint COM session helper.'),
    @('LinuxPostBuild.cs',      'Post-build Linux verification helpers.'),
    @('Evidence.cs',            'Evidence model / hashing primitives.'),
    @('InputSimulator.cs',      'Keyboard/mouse SendInput P/Invoke.'),
    @('NativeMethods.cs',       'Win32 P/Invoke for window mgmt.')
)

H2 '9.2 Stages/'
Tbl @('File','Role') @(
    @('Stage1_PreFlightChecker.cs',    'Pre-flight checks; download last-good.'),
    @('Stage2_PresentationManager.cs', 'PowerPoint orchestration.'),
    @('Stage3_JenkinsBuildRunner.cs',  'Jenkins trigger + monitor + artifact pull.'),
    @('Stage4_ConsoleScriptRunner.cs', 'SSH script execution with typewriter effect.'),
    @('Stage5_EvidenceWriter.cs',      'Hashing, manifest, Thank-You slide.'),
    @('RollbackManager.cs',            'Cleanup on failure.')
)

H2 '9.3 UI/'
Tbl @('File','Role') @(
    @('SettingsForm.cs',        '5-tab settings dialog (main UI).'),
    @('ScriptBuilder.cs',       'Discovers remote services, generates witness scripts.'),
    @('ScriptDefinition.cs',    'Witness script model.'),
    @('WitnessScriptTracker.cs','JSON-based tracker with SHA-256 comparison.'),
    @('ScriptPreparePanel.cs',  'Script preparation UI panel.')
)

# ============== 10. Glossary ==============
H1 '10. Glossary'
Tbl @('Term','Meaning') @(
    @('ACEREST 3.0',          'IGT product whose installer is being witnessed.'),
    @('PaPush',               'Linux script that pushes built artifacts into the Image/ folder.'),
    @('Witness Script',       'Auto-generated bash file run on the Linux host to demonstrate the build outputs.'),
    @('Run Folder',           'Timestamped output directory under sysdev/runs/.'),
    @('Crumb',                'Jenkins CSRF token required for POSTs.'),
    @('Typewriter Effect',    'Visual effect where commands are printed char-by-char before execution.'),
    @('Framework-Dependent',  'A build that requires .NET runtime to be installed on the target machine.')
)

H2 'Document End'
$today = Get-Date -Format 'yyyy-MM-dd HH:mm'
P "For canonical, always-up-to-date feature details refer to FEATURES.md in the repository root. This document is a snapshot generated on $today."

# ---------- Footer ----------
[void]$rtf.AppendLine('}')

# ---------- Write file ----------
[System.IO.File]::WriteAllText($outFile, $rtf.ToString(), [System.Text.Encoding]::ASCII)

$len = (Get-Item $outFile).Length
Write-Host "Wrote $outFile ($([math]::Round($len/1KB,1)) KB)" -ForegroundColor Green
