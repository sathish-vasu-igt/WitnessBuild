# WitnessBuild — Copilot Agent Instructions

> For full feature/UI/architecture details see [FEATURES.md](../FEATURES.md). This file is a quick agent-oriented summary; do not duplicate content here — update FEATURES.md instead.

## Project Overview
WitnessBuild is a .NET 8 Windows Forms application that automates witness build evidence collection. It orchestrates a 5-stage pipeline: pre-flight checks, PowerPoint creation with screen recording, Jenkins build monitoring, remote Linux script execution via SSH, and evidence packaging.

## Tech Stack
- **Framework:** .NET 8 (`net8.0-windows10.0.19041.0`), WinForms
- **Build:** Must use .NET Framework MSBuild (not `dotnet build`) due to COM Interop for PowerPoint
- **MSBuild Path:** `C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe`
- **COM Interop:** PowerPoint automation (causes MSB4803 with `dotnet build`)
- **NuGet:** 4 packages — `Microsoft.Extensions.Configuration` family only
- **SSH/SCP:** Process-based via `SshHelper.cs`, 120s default timeout
- **AI (optional):** `AiService.cs` — 6 providers, advisory-only, zero new NuGet packages

## Architecture

### Pipeline Stages (Program.cs → MainAsync)
1. **Stage1_PreFlightChecker** — Verify directories, Jenkins access, SSH key, Linux reachability
2. **Stage2_PresentationManager** — Open PowerPoint, create title slide, start screen recording
3. **Stage3_JenkinsBuildRunner** — Trigger build, capture console in browser, download artifacts
4. **Stage4_ConsoleScriptRunner** — Run papush script on Linux, discover services, witness sha1sum verification
5. **Stage5_EvidenceWriter** — Thank You slide, stop recording, write SHA-256 hashes, manifest.json

### Key Files
| File | Purpose |
|------|---------|
| `UI/SettingsForm.cs` | Main 5-tab settings dialog (Jenkins, PPT, SSH/Run, File Copy, AI Agent) |
| `UI/ScriptBuilder.cs` | Discovers remote services, generates witness scripts |
| `UI/WitnessScriptTracker.cs` | JSON-based tracker with SHA-256 hash comparison |
| `UI/ScriptPreparePanel.cs` | Script preparation UI panel |
| `AiService.cs` | LLM client (Ollama/OpenAI/Azure/AWS Bedrock/GitHub Copilot) |
| `SshHelper.cs` | SSH/SCP process wrapper (RunSshAsync, RunScpAsync, RunProcessAsync) |
| `Settings.cs` | All configuration properties |
| `SettingsLoader.cs` | Loads/saves appsettings.json, auto-detects SSH keys |
| `JenkinsClient.cs` | Jenkins API client |
| `NativeMethods.cs` | P/Invoke for window management |
| `InputSimulator.cs` | Keyboard/mouse simulation for recording |

### Stages Directory
| File | Purpose |
|------|---------|
| `Stages/Stage1_PreFlightChecker.cs` | Pre-flight validation, artifact download |
| `Stages/Stage2_PresentationManager.cs` | PowerPoint COM automation |
| `Stages/Stage3_JenkinsBuildRunner.cs` | Jenkins build trigger/monitor |
| `Stages/Stage4_ConsoleScriptRunner.cs` | SSH script execution with typewriter effect |
| `Stages/Stage5_EvidenceWriter.cs` | Evidence collection and hashing |
| `Stages/RollbackManager.cs` | Cleanup on failure |

## Linux Server
- **Host:** 10.230.161.134 (Firestorm36-bastion)
- **OS:** RHEL 9.6
- **User:** root
- **Auth:** SSH key (~/.ssh/id_ed25519)
- **Push Folder:** `/root/bak-make-acerest-installer/ACEREST3.0`

## Key Patterns

### Visible Terminal Execution
Scripts run in maximized visible terminals for screen recording:
```csharp
// Write bat file with dark theme
File.WriteAllText(batFile, $"@echo off\ncolor 0A\ntitle ...\nssh ... \"bash '...'\"");
// Launch maximized and wait
var psi = new ProcessStartInfo {
    FileName = "cmd.exe",
    Arguments = $"/c start /max /wait \"Title\" cmd /c \"{batFile}\""
};
```

### Witness Script Generation
- `ScriptBuilder.DiscoverRemoteServicesAsync()` finds `Image/` and `Src/` folders
- `ScriptBuilder.GenerateDiscoveredScript()` creates flat, explicit per-service commands
- PaPush lines are **comments** (already executed), not re-executable
- Each artifact gets its own witness file: `Scripts/witness_<artifactName>.sh`

### Typewriter Effect (for recording)
Runner wrapper displays commands character-by-character:
```bash
echo 'command' | while IFS= read -r -n1 c; do printf "%s" "$c"; sleep 0.02; done
```
- 1s pause after typing, 2s pause after execution
- Stops immediately on any command failure (`$?` check)

### SSH Terminal Issues (Solved)
- `export TERM=xterm` required to fix `tput` errors
- Process tracking via bat file + `cmd.exe /c start /max /wait`
- `EscapeBashString()` only escapes single quotes

## UI Structure (SettingsForm.cs)
```
Form (maximized)
├── TabControl (5 tabs)
│   ├── Tab 0: "Jenkins / General" — URL, credentials, recursive job picker, branch picker
│   ├── Tab 1: "PPT Slides" — Slide titles/subtitles, theme/font/colors, timing & timeout spinners
│   ├── Tab 2: "SSH / Run Pipeline" — Host, user, key, remote dest dir, Test SSH, ▶ Run on Linux, script preview
│   ├── Tab 3: "File Copy" — 3-stage copy (Configure → Discover services → Execute SCP/local copy)
│   └── Tab 4: "AI Agent" — LLM provider config, Test connection, Setup guide, Ask AI chatbot
└── Button Panel — Save Settings, Cancel
```

## Conventions
- 4 NuGet packages (`Microsoft.Extensions.Configuration` family) — keep dependency footprint minimal
- Settings stored in `appsettings.json`
- Scripts stored in `Scripts/` directory
- Runs stored in `sysdev/runs/<timestamp>/`
- Tracker JSON in `bin/Debug/.../witness_scripts.json`
- Build artifacts are `.sh` files (papush scripts from Jenkins)

## Common Issues & Solutions
| Issue | Solution |
|-------|----------|
| `dotnet build` fails with MSB4803 | Use .NET Framework MSBuild |
| SSH `tput` errors | `export TERM=xterm` |
| Stale preview showing wrong witness | Clear preview on new artifact detection |
| Papush re-execution in witness | Make papush lines comments in generated script |
| Typewriter eats spaces | Use `while IFS= read -r -n1 c` instead of `fold -w1` |
| Process tracking unreliable | Use bat file + `cmd.exe /c start /max /wait` |

## Testing
- Server must be reachable: `ssh root@10.230.161.134 "echo OK"`
- Local reference data: `C:\Users\c-vasus\Downloads\bak-make-acerest-installer\ACEREST3.0`
- 8 services: BOM, BucketsBalances, Config, Installer, MarketingOps, PlayerEval, PlayerSearch, Service
