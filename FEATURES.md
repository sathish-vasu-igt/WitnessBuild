# WitnessBuild — Features & Functionalities

> **Single source of truth for WitnessBuild capabilities.**
> .NET 8 Windows Forms application that automates witness build evidence collection.
> Orchestrates a 5-stage pipeline: pre-flight checks, PowerPoint recording, Jenkins build, SSH script execution, and evidence packaging.

> Other docs ([README.md](README.md), [.github/copilot-instructions.md](.github/copilot-instructions.md), [Presentation/](Presentation)) reference this file rather than duplicating content. Update this file first when behavior changes.

---

## Table of Contents

1. [Application Overview](#1-application-overview)
2. [UI — Settings Form (5 Tabs)](#2-ui--settings-form-5-tabs)
3. [Pipeline Stages](#3-pipeline-stages)
4. [Recording & Video](#4-recording--video)
5. [SSH & Linux Execution](#5-ssh--linux-execution)
6. [Jenkins Integration](#6-jenkins-integration)
7. [Script Generation & Discovery](#7-script-generation--discovery)
8. [File Copy (Tab 4)](#8-file-copy-tab-4)
9. [Evidence Collection](#9-evidence-collection)
10. [Configurable Settings](#10-configurable-settings)
11. [Error Handling & Rollback](#11-error-handling--rollback)
12. [Architecture & Key Patterns](#12-architecture--key-patterns)
13. [AI / LLM Integration (Implemented)](#13-ai--llm-integration-implemented)
14. [File Reference](#14-file-reference)

---

## 1. Application Overview

| Property | Value |
|----------|-------|
| **Framework** | .NET 8 (`net8.0-windows10.0.19041.0`), WinForms |
| **Build Tool** | .NET Framework MSBuild (COM Interop for PowerPoint) |
| **Dependencies** | 4 NuGet packages — `Microsoft.Extensions.Configuration` family only |
| **Config** | `appsettings.json` (hierarchical keys, env overrides) |
| **Output** | `sysdev/runs/<timestamp>/` per run |

### Single Execution Path
- **UI Pipeline** — `SettingsForm → ▶ Run on Linux` button runs the complete flow:
  Jenkins build → PPT recording → SSH script execution → evidence packaging
- No separate CLI pipeline — all execution goes through the UI

---

## 2. UI — Settings Form (5 Tabs)

### Form Layout
- **Size**: 1050×800, maximized on open
- **Bottom Bar**: Save Settings, Cancel (always visible)
- **Tabs**: Jenkins / General · PPT Slides · SSH / Run Pipeline · File Copy · AI Agent

### Tab 1: Jenkins / General

| Feature | Description |
|---------|-------------|
| Jenkins URL | Server base URL |
| User / API Token | Authentication credentials (token masked with show/hide) |
| Build Timeout | Max wait for build completion (seconds) |
| Witness Title | Auto-filled from repo + branch name |
| Sysdev Directory | Base output directory |
| Repo Filter | Real-time text filter across all fetched Jenkins jobs |
| Job/Repo Dropdown | Fetches jobs recursively with 🔄 button |
| Branch Dropdown | Fetches branches from multibranch pipeline |

### Tab 2: PPT Slides + Timing Settings

**Slide Customization:**

| Slide | Fields | Placeholders |
|-------|--------|-------------|
| Slide 1 — Title | Title, Subtitle | `{RunId}` |
| Slide 2 — Build In Progress | Title, Subtitle | `{BuildNumber}`, `{JobPath}`, `{Timestamp}`, `{BuildUrl}` |
| Slide 3 — Thank You | Title, Subtitle | `{BuildNumber}`, `{Result}`, `{Duration}`, `{Timestamp}` |

**Slide Design (Font & Colors):**

| Setting | Options | Default |
|---------|---------|----------|
| Slide Theme | Dark Navy, Midnight, Charcoal, Ocean Blue, Forest Green, Burgundy, Slate, Light, Classic White, Custom | Dark Navy |
| Font Family | Segoe UI, Segoe UI Light, Calibri, Arial, Consolas, Verdana, Tahoma, Trebuchet MS | Segoe UI |
| Title Font Size | 18–54 | 36 |
| Slide Bg Color | Color picker | Dark navy |
| Title Color | Color picker | White |
| Subtitle Color | Color picker | Light gray |

- **Theme presets** auto-set background, title, and subtitle colors
- **Custom colors** override: clicking any swatch switches theme to "Custom"
- **Live preview** panel shows slide appearance before running
- Applied via COM Interop to all 3 witness slides at runtime

**Timing & Timeout Controls (NumericUpDown spinners):**

| Section | Setting | Default | Range |
|---------|---------|---------|-------|
| SSH & File Transfer | SSH Timeout (s) | 120 | 10–3600 |
| SSH & File Transfer | SCP Timeout (s) | 600 | 30–7200 |
| Jenkins Polling | HTTP Timeout (s) | 30 | 5–300 |
| Jenkins Polling | Poll Interval (s) | 5 | 1–60 |
| Recording & Video | FFmpeg FPS | 15 | 5–60 |
| Recording & Video | FFmpeg Stop Timeout (s) | 60 | 10–300 |
| Recording & Video | Start Delay (ms) | 3000 | 500–15000 |
| Recording & Video | Slide Hold (s) | 5 | 1–30 |
| Typewriter Effect | Char Delay (ms) | 20 | 5–200 |
| Typewriter Effect | Pre-Exec Pause (ms) | 1000 | 100–5000 |
| Typewriter Effect | Post-Exec Pause (ms) | 2000 | 100–10000 |

### Tab 3: SSH / Run Pipeline

| Feature | Description |
|---------|-------------|
| SSH Host / User / Key | Connection config (key auto-detected from `~/.ssh/`) |
| Remote Dest Dir | Dropdown populated via SSH directory listing |
| 🔌 Test SSH | Tests connection, shows time + OS + uptime |
| 📂 Fetch Dirs | Lists `/root` subdirectories into dropdown |
| ▶ Run on Linux | Complete end-to-end pipeline execution from UI |
| Script Preview | Dark-themed RichTextBox showing generated scripts |

### Tab 4: File Copy (3-Stage)

| Stage | Feature |
|-------|---------|
| Stage 1 — Configure | Source (SSH auto-filled), Destination (folder browser) |
| Stage 2 — Discover | DataGridView with categories, per-row destination, Select/Unselect All |
| Stage 3 — Copy | Progress bar, SCP download + local file copy, error summary |

---

## 3. Pipeline Stages

### Stage 1: Pre-Flight Checker (`Stage1_PreFlightChecker.cs`)

| Check | Description |
|-------|-------------|
| Directory creation | Creates + write-tests RunDir, JenkinsDir, ArtifactsDir, ScriptsDir, SecurityDir, MediaDir |
| PPT save path | Verifies output directory is writable |
| Jenkins access | HTTP GET to job API to verify credentials |
| Artifact download | Downloads `make*papush*.sh` from last successful build (non-fatal) |
| SSH key setup | Auto-detects or generates key; re-deploys on connection failure |
| Linux access | TCP connect to port 22 (10s timeout) |
| Remote folder | Creates/cleans remote run directory via SSH |

### Stage 2: PowerPoint & Recording (`Stage2_PresentationManager.cs`)

| Feature | Description |
|---------|-------------|
| Open PowerPoint | COM Interop, creates new presentation |
| Title slide | Slide 1 with customizable title + subtitle |
| Slide design | User-chosen theme, font, colors applied via COM |
| Screen recording | PPT native or FFmpeg fallback |
| Build In Progress slide | Slide 2 added when build starts |
| Thank You slide | Slide 3 added when build completes |
| Stop & save | Stops recording, saves PPTX, exports embedded video, closes PowerPoint |

### Stage 3: Jenkins Build (`Stage3_JenkinsBuildRunner.cs`)

| Feature | Description |
|---------|-------------|
| Trigger build | POST with SCRIPT parameter (auto-discovers from prior build) |
| Console in browser | Opens build console URL, scrolls to bottom for recording |
| Stream logs | Progressive console log → `console.log` + `console.jsonl` |
| Wait for completion | Polls build API at configurable interval |
| Download artifacts | All artifacts preserved with directory structure |
| Build metadata | Saves `build_info.json`, `job_url.txt`, `build_url.txt` |

### Stage 4: SSH Script Execution (`Stage4_ConsoleScriptRunner.cs`)

| Feature | Description |
|---------|-------------|
| Download artifact | `wget` with Jenkins auth on Linux server |
| Run papush | Visible terminal with typewriter effect for recording |
| Service discovery | Multi-level: script parsing → SSH variable resolve → `find` → retry |
| Generate witness script | Per-service `sha1sum` on Image + Src files |
| Run witness script | Visible terminal with per-command error tracking |
| Result tracking | Remote result files (`STATUS=SUCCESS/FAILED`) |

### Stage 5: Evidence Writer (`Stage5_EvidenceWriter.cs`)

| Output | Description |
|--------|-------------|
| `security/sha256sums.txt` | SHA-256 hashes of all files in run directory |
| `manifest.json` | Run metadata: ID, job, build number, result, timestamps, duration |

---

## 4. Recording & Video

### Dual Recording Strategy
1. **PPT Screen Recording** (preferred)
   - Checks `CommandBars.GetEnabledMso("ScreenRecording")`
   - COM automation: `ExecuteMso` → mouse drag area → `Win+Shift+R` to start
   - Stop: `Win+Shift+Q` → waits for file size stabilization
2. **FFmpeg Fallback** (automatic if PPT unavailable)
   - `-f gdigrab -framerate {fps} -i desktop` (configurable FPS)
   - `-c:v libx264 -preset ultrafast -pix_fmt yuv420p`
   - No `-movflags +faststart` (prevents corruption on kill)
   - Auto-restarts on crash with segment naming (`_part1`, `_part2`, etc.)

### Video Export
- Extracts embedded video from PPTX (ZIP → `ppt/media/`)
- Validates MP4 header (`ftyp` atom check)
- Supports: mp4, m4v, wmv, mpeg, avi

### Health Check
- `EnsureRecordingActive()` — detects FFmpeg crash, auto-restarts with new segment

---

## 5. SSH & Linux Execution

### SSH Capabilities (`SshHelper.cs`)

| Method | Purpose |
|--------|---------|
| `RunSshAsync` | Execute command, returns (code, stdout, stderr) |
| `RunScpAsync` | Upload local file to remote |
| `RunScpDownloadAsync` | Download single remote file |
| `RunScpRecursiveDownloadAsync` | Download remote directory |

### SSH Options
- `StrictHostKeyChecking=accept-new` — auto-accept new hosts
- `BatchMode=yes` — no interactive prompts
- Identity file from config or auto-detected
- Configurable timeout (kills process tree on expiry)

### Visible Terminal Execution
```
.bat file → cmd.exe /c start /max /wait → ssh -t user@host "bash 'script.sh'"
```
- Dark theme terminal (`color 0A`) for recording contrast
- ANSI color-coded banners (cyan headers, green prompts, red errors, purple sections)
- SSH keepalive: `ServerAliveInterval=30`, `ServerAliveCountMax=120` (1hr max)
- `export TERM=xterm` to fix `tput` errors on RHEL

### Typewriter Effect (for recording)
- Per-character typing with configurable delay (default 20ms)
- Fake `user@host:path$` prompt before each command
- Pause after typing before executing (default 1s)
- Pause after execution to show results (default 2s)
- Section headers as colored banners
- On failure: red error box with line number + 10s pause

---

## 6. Jenkins Integration

### JenkinsClient Features (`JenkinsClient.cs`)

| Feature | Description |
|---------|-------------|
| Recursive job discovery | Fetches all jobs including nested folders and multibranch pipelines |
| Branch listing | Lists branches in multibranch pipeline |
| Build trigger | POST with optional SCRIPT parameter |
| Queue → Executor tracking | Polls queue API until build starts |
| Build result polling | Polls build API at configurable interval |
| Progressive log streaming | Downloads console log in chunks → plain text + JSONL |
| Artifact download | All artifacts with directory structure preserved |
| Build deletion | Stop (if running) + delete + reset next build number (3 approaches: plugin query param, plugin form data, Groovy script console) |
| CRUMB (CSRF) support | Auto-fetches crumb for POST requests |
| URL encoding | Double-encodes `%2F` for branch names with slashes |

---

## 7. Script Generation & Discovery

### Push Folder Parsing (`ScriptBuilder.cs`)
- Extracts target folder from papush script via regex
- Variable assignments (`DEST=`, `PUSH_DIR=`, `PUSHFOLDER=`, etc.)
- `mkdir`/`cp`/`rsync`/`mv` target analysis
- Resolves `~/` to `/root/`, relative paths to `/root/`

### SSH Variable Resolution
- Sends variable block to Linux via SSH for expansion
- Handles conditionals (`if/then/else/fi`), loops (`for/done`), functions

### Service Discovery (Multi-Level Fallback)
1. Parse push folder from script
2. SSH-resolve variable expansion
3. Broad `find` for Image/Src folders
4. Retry with configurable waits (up to 4 attempts)

### Witness Script Generation
- **Phase 1**: PaPush record (commented — already executed)
- **Phase 2**: Navigate to push folder
- **Phase 3**: Per-service `sha1sum` on Image + Src files
- **Phase 4**: Download Jenkins console log
- **Phase 5**: Verify all SHA1 checksums

### Service Comparison
- `CompareServicesByArtifact()` — matches declared vs discovered services
- Reports: matched, declared-but-not-found, found-but-not-declared

---

## 8. File Copy (Tab 4)

### 3-Stage Workflow

**Stage 1 — Configure:**
- Source path: auto-filled from SSH Remote Dest Dir (read-only)
- Destination path: local/network share with folder browser

**Stage 2 — Discover Services:**
- SSH `find -mindepth 1 -maxdepth 2 -type d` on source
- Pattern matching: `_service`, `_installer`, `_bom` (case-insensitive)
- Falls back to top-level folders if no pattern match
- Auto-discovers local items from latest `sysdev/runs/`:
  - **Media** — `.mp4` recordings
  - **Scripts** — witness `.sh` scripts
  - **Evidence** — `witness.pptx`, `manifest.json`, `sha256sums.txt`

**Discovery Grid (DataGridView):**

| Column | Description |
|--------|-------------|
| ✓ Copy | Checkbox (Select All / Unselect All buttons) |
| Name | Service/artifact name |
| Category | Color-coded: Service (green), Installer (blue), BOM (amber), Media (purple), Scripts (olive), Evidence (crimson) |
| Files | Count of files to copy |
| Remote Path | SSH path or local folder |
| Destination Folder | Per-row editable, pre-filled as `destPath\Category\Name` |
| Browse | Folder browser per row |

**Stage 3 — Execute Copy:**
- Confirmation dialog with per-row destination mapping
- SCP download for SSH items (configurable timeout)
- `File.Copy` for local items
- Progress bar + per-file status
- Error summary with failed file list

### Tab 5: AI Agent

Optional LLM provider configuration. See [§ 13](#13-ai--llm-integration-implemented) for the full description (6 supported providers, 5 AI agents, in‑app chatbot, setup guide).

---

## 9. Evidence Collection

### Output Structure
```
sysdev/runs/<timestamp>/
├── jenkins/
│   ├── artifacts/          # Downloaded build artifacts
│   ├── console.log         # Full console output
│   ├── console.jsonl       # Timestamped console lines
│   ├── build_info.json     # Jenkins build metadata
│   ├── job_url.txt         # Job URL
│   └── build_url.txt       # Build URL
├── scripts/                # Generated witness scripts
├── media/                  # Screen recordings (.mp4)
├── security/
│   └── sha256sums.txt      # SHA-256 hashes of all files
├── witness.pptx            # PowerPoint with recording
└── manifest.json           # Run metadata
```

### Script Tracking (`WitnessScriptTracker.cs`)
- JSON-based tracker at `witness_scripts.json`
- Tracks: artifact hash, witness script content, discovered services
- Reuses cached script if artifact unchanged (SHA-256 comparison)

---

## 10. Configurable Settings

### `appsettings.json` Structure

```json
{
  "Jenkins": {
    "Url": "https://jenkins.tools.igt.com",
    "User": "...",
    "ApiToken": "...",
    "Job": "ACERESTCore/ACEREST.UmbrellaChart/proto%2FFunctional-Testing",
    "BuildTimeoutSeconds": 7200
  },
  "SysdevDir": "C:\\sysdev",
  "WitnessTitle": "Umbrella Chart",
  "Ssh": { "Path": "ssh", "ScpPath": "scp" },
  "Linux": {
    "Host": "10.230.161.134",
    "User": "root",
    "KeyPath": "",
    "DestDir": "/root/witness_runs"
  },
  "Slides": {
    "Slide1Title": "", "Slide1Subtitle": "Run: {RunId}",
    "Slide2Title": "Build #{BuildNumber} In Progress…",
    "Slide2Subtitle": "Job: {JobPath}\nBuild: #{BuildNumber}\n...",
    "Slide3Title": "Thank You",
    "Slide3Subtitle": "Build #{BuildNumber} — {Result}\n..."
  },
  "Timings": {
    "SshTimeoutSeconds": 120,
    "ScpTimeoutSeconds": 600,
    "JenkinsHttpTimeoutSeconds": 30,
    "JenkinsPollIntervalSeconds": 5,
    "FfmpegFramerate": 15,
    "FfmpegStopTimeoutSeconds": 60,
    "RecordingDelayMs": 3000,
    "SlideHoldSeconds": 5
  },
  "LinuxScript": {
    "TypingDelayMs": 20,
    "CommandPauseMs": 1000,
    "PostExecPauseMs": 2000,
    "WorkDir": null,
    "ProductName": null,
    "HashExtensions": "tar.gz,tgz",
    "PushFolder": "",
    "CustomScriptPath": null
  }
}
```

### Configuration Loading Priority
1. `appsettings.json` (required)
2. `appsettings.{DOTNET_ENVIRONMENT}.json` (optional override)
3. Environment variables prefixed `WITNESS_`

---

## 11. Error Handling & Rollback

### Failure Cleanup (in `SettingsForm.RunScriptOnLinuxVisibleAsync`)

On failure, cleanup runs in this order (all best-effort):

| Step | Action |
|------|--------|
| 1. Close PowerPoint | Stops recording without saving, closes presentation + quits PPT (no files kept) |
| 2. Delete Jenkins build | Stops if running, deletes build, resets next build number to deleted build # |
| 3. Navigate to previous build | Opens browser to build #(N-1) so Jenkins shows the correct state |
| 4. Delete local run directory | Removes `sysdev/runs/<timestamp>/` entirely |
| 5. Clean remote folder | `rm -rf` remote run directory via SSH |
| 6. Show error dialog | Brings form to foreground (`TopMost`), shows error + cleanup status |

### Build Number Reset (3 Approaches)
1. **Plugin query param** — `POST {job}/nextbuildnumber/submit?nextBuildNumber=N`
2. **Plugin form data** — `POST {job}/nextbuildnumber/submit` with form body
3. **Groovy script console** — `Jenkins.instance.getItemByFullName(...).updateNextBuildNumber(N)`

### Error Dialog
- Shows after all cleanup is complete (PPT closed, build deleted, files cleaned)
- Includes cleanup status: whether build was deleted and build number was reset
- Brought to foreground with `TopMost + BringToFront + Activate`

### Error Isolation
- Each cleanup step wrapped in try/catch
- Failure in one step doesn't prevent others
- Cleanup results shown in the error dialog

### Recording Resilience
- FFmpeg auto-restarts on crash with segment numbering
- PPT recording detected via file size stabilization
- `EnsureRecordingActive()` health check between stages
- Stop timeout configurable (default 60s)

---

## 12. Architecture & Key Patterns

| Pattern | Description |
|---------|-------------|
| **Visible terminal for evidence** | Scripts run in maximized `cmd.exe` with dark theme for recording |
| **Typewriter effect** | Character-by-character typing with configurable delays |
| **Result tracking** | Remote result files (`/tmp/*_result_*.txt`) across SSH sessions |
| **Multi-level service discovery** | Script parsing → SSH variable resolve → find → retry |
| **Recording resilience** | FFmpeg auto-restart, PPT file size stabilization |
| **No NuGet** | All functionality on .NET 8 framework + COM Interop |
| **COM Interop** | PowerPoint automation via `Microsoft.Office.Interop.PowerPoint` |
| **P/Invoke** | Window management via `user32.dll` (focus, minimize, maximize) |
| **Process-based SSH** | No SSH library — runs `ssh.exe`/`scp.exe` directly |
| **Keyboard simulation** | `keybd_event` / `SendInput` for recording control shortcuts |

---

## 13. AI / LLM Integration (Implemented)

### Current Status: AI Fully Integrated — 6 Providers, 5 AI Agents

WitnessBuild now includes a **built-in AI layer** powered by `AiService.cs` — a lightweight LLM client using raw `HttpClient` calls. **Zero new NuGet packages** were added (only the 4 `Microsoft.Extensions.Configuration` packages already in use). AI enhances the tool as an optional, best-effort layer — the core 5-stage pipeline remains fully deterministic.

### Supported AI Providers

| # | Provider | Endpoint | Auth | Best For |
|---|----------|----------|------|----------|
| 1 | **Ollama** | `http://localhost:11434` | None | Air-gapped / local / free |
| 2 | **OpenAI** | `https://api.openai.com` | API Key | Direct OpenAI access |
| 3 | **Azure OpenAI** | Your Azure endpoint | API Key + API Version | Enterprise / compliance |
| 4 | **AWS Bedrock** | AWS regional endpoint | Access Key + Secret Key (SigV4) | AWS-native environments |
| 5 | **GitHub Copilot** | `https://models.inference.ai.azure.com` | GitHub PAT (Classic, zero scopes) | Free tier, easy setup |
| 6 | **None** | — | — | Disable AI entirely |

### 5 AI Agents (What They Do)

| # | Agent | Trigger | Input | Output |
|---|-------|---------|-------|--------|
| 1 | **Script Parser** | Push folder regex fails | Shell script content | `{ pushFolder, services[] }` JSON |
| 2 | **Build Failure Diagnosis** | Jenkins build fails | Console log (last 200 lines) | Root cause + recommended fix |
| 3 | **Evidence Summarizer** | Build succeeds → evidence finalized | Evidence manifest | `ai_summary.md` auditor-friendly report |
| 4 | **Recovery Advisor** | Any pipeline stage fails | Error message + context | Step-by-step recovery actions |
| 5 | **Witness Script Generator** | Service discovery returns 0 services | Remote directory listing | Complete witness bash script |

> **Smart push-folder fallback** — beyond the five agents, `FindPushFolderAsync` lets the LLM pinpoint the correct push folder from a raw `ls -R` remote listing when both regex and script parsing fail, keeping discovery automatic on any repo layout. It is a best-effort helper within the push-folder discovery flow, not a separate agent.

### Automatic Fallback Chain

AI is **best-effort** — if AI fails or is disabled, the pipeline continues:

```
Push Folder Discovery:
  1. Regex parsing (10+ patterns)           ← always tried first
  2. AI ParseScriptAsync()                  ← if regex fails
  3. AI FindPushFolderAsync() from `ls -R`  ← if parse fails
  4. Manual SSH bash expansion              ← final fallback

Service Discovery:
  1. SSH folder traversal (ls, find)        ← always tried first
  2. AI GenerateWitnessScriptAsync()        ← if 0 services found

Build Failure:
  1. Show raw error to user                 ← always
  2. AI DiagnoseBuildFailureAsync()         ← adds diagnosis overlay
  3. AI SuggestRecoveryAsync()             ← adds fix suggestions
```

### AI Agent Tab (Tab 5 in Settings UI)

| Field | Description |
|-------|-------------|
| **Provider** | Dropdown: None / Ollama / OpenAI / AzureOpenAI / AwsBedrock / GitHubCopilot |
| **Endpoint** | Auto-filled per provider, editable |
| **Model** | Auto-filled (e.g., `gpt-4o-mini`), editable |
| **API Key** | Masked text field (show/hide toggle) |
| **Timeout** | Seconds to wait for AI response (default: 30) |
| **AWS Region** | Shown only for AWS Bedrock |
| **AWS Access Key / Secret Key** | Shown only for AWS Bedrock |
| **� Test Connection** | Validates AI connection with a test prompt |
| **📖 Setup Guide** | Shows provider-specific step-by-step API key generation instructions |
| **💬 Ask AI** | Opens an AI chatbot to answer questions about WitnessBuild settings & usage |

### 📖 Setup Guide (Provider-Specific)

Clicking **📖 Setup Guide** shows step-by-step instructions based on the selected provider:

| Provider | Guide Contents |
|----------|----------------|
| **GitHubCopilot** | github.com/settings/tokens → Classic PAT → zero scopes → paste token |
| **OpenAI** | platform.openai.com/api-keys → Create secret key → paste |
| **AzureOpenAI** | Azure Portal → OpenAI resource → Keys and Endpoint → copy Key 1 + Endpoint |
| **AwsBedrock** | IAM console → Create access key → attach AmazonBedrockFullAccess → enable model access |
| **Ollama** | Download ollama.com → `ollama pull phi3:medium` → runs on localhost:11434 |

### 💬 AI Chatbot (Built-In Help)

Clicking **💬 Ask AI** opens an interactive chat dialog where users can ask questions about WitnessBuild:

- Uses the currently configured AI provider to answer
- Pre-loaded with WitnessBuild knowledge (pipeline, tabs, SSH, Jenkins, AI agents, API keys)
- **Quick question buttons** for common topics: SSH setup, pipeline, API keys, AI agents, troubleshooting
- Dark-themed chat UI with full conversation history
- Requires a working AI provider connection

### Configuration (`appsettings.json`)

```json
{
  "Ai": {
    "Provider": "GitHubCopilot",
    "Endpoint": "https://models.inference.ai.azure.com",
    "Model": "gpt-4o-mini",
    "ApiKey": "<your-github-pat>",
    "TimeoutSeconds": 30,
    "AwsRegion": "",
    "AwsAccessKey": "",
    "AwsSecretKey": ""
  }
}
```

### Quick Start: GitHub Copilot (Recommended)

1. Go to [github.com/settings/tokens](https://github.com/settings/tokens)
2. Generate a **Classic** token — **zero scopes** needed
3. In WitnessBuild → Tab 5 (AI Agent) → select **GitHubCopilot**
4. Paste the token → click **🧪 Test AI** → should return "AI connection successful"

### Technical Implementation

- **File**: `AiService.cs` (~450 lines)
- **Architecture**: Raw `HttpClient` → LLM API (chat/completions)
- **AWS Bedrock**: Full SigV4 signing via `System.Security.Cryptography` (no SDK)
- **All agents return `null` on failure** — never blocks the pipeline
- **Zero NuGet packages** — uses only `System.Net.Http.HttpClient`

### Risks & Mitigations (Applied)

| Risk | Mitigation (Implemented) |
|------|--------------------------|
| **Non-determinism** | AI is advisory only; core pipeline stays deterministic |
| **Latency** | 30s timeout; AI runs in parallel where possible |
| **Hallucination** | AI output validated before use; regex remains primary |
| **Service outage** | Automatic fallback to non-AI path on any failure |
| **Data leakage** | Ollama option for fully local / air-gapped environments |
| **Compliance** | AI-generated content clearly labeled (`ai_summary.md`) |

---

## 14. File Reference

| File | Purpose |
|------|---------|
| `Program.cs` | Entry point, 5-stage pipeline orchestration |
| `Settings.cs` | All configuration properties (incl. AI provider config) |
| `SettingsLoader.cs` | Loads/saves `appsettings.json` with env overrides |
| `AiService.cs` | Lightweight LLM client — 6 providers, 5 AI agents, SigV4 signing |
| `SshHelper.cs` | SSH/SCP process wrapper |
| `JenkinsClient.cs` | Jenkins REST API client |
| `Evidence.cs` | SHA-256 hash writer |
| `NativeMethods.cs` | P/Invoke for window management |
| `InputSimulator.cs` | Keyboard/mouse simulation |
| `UI/SettingsForm.cs` | Main 5-tab settings dialog (incl. AI Agent tab) + Run on Linux pipeline |
| `UI/ScriptBuilder.cs` | Service discovery + witness script generation |
| `UI/ScriptDefinition.cs` | Script definition data model |
| `UI/WitnessScriptTracker.cs` | JSON-based script tracker with SHA-256 |
| `UI/ScriptPreparePanel.cs` | Reserved for future use |
| `Stages/Stage1_PreFlightChecker.cs` | Pre-flight validation + artifact download |
| `Stages/Stage2_PresentationManager.cs` | PowerPoint COM + FFmpeg recording |
| `Stages/Stage3_JenkinsBuildRunner.cs` | Jenkins build trigger/monitor |
| `Stages/Stage4_ConsoleScriptRunner.cs` | SSH script execution with typewriter |
| `Stages/Stage5_EvidenceWriter.cs` | Evidence hashing + manifest |
| `Stages/RollbackManager.cs` | 4-step failure cleanup |
