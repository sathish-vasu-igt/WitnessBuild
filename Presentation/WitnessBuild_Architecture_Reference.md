# WitnessBuild — Architecture & Technology Reference

---

## 1. System Architecture

```
╔═══════════════════════════════════════════════════════════════════╗
║                    WitnessBuild Application                       ║
║                    (.NET 8.0 / Windows Forms / STA Thread)        ║
╠═══════════════════════════════════════════════════════════════════╣
║                                                                   ║
║  ┌──────────────────────────────────────────────────────────────┐ ║
║  │                    UI Layer                                   │ ║
║  │  SettingsForm.cs (Windows Forms, 5-Tab UI)                   │ ║
║  │  ├── Jenkins / General Tab                                    │ ║
║  │  ├── PPT Slides Tab (+ Slide Design: theme, font, colors)    │ ║
║  │  ├── SSH / Run Pipeline Tab                                   │ ║
║  │  ├── File Copy Tab (3-stage discovery + SCP/local copy)      │ ║
║  │  └── AI Agent Tab (6 providers, 5 AI agents, chatbot)        │ ║
║  └──────────────────────────────────────────────────────────────┘ ║
║                              │                                    ║
║                              ▼                                    ║
║  ┌──────────────────────────────────────────────────────────────┐ ║
║  │                 Pipeline Orchestrator                         │ ║
║  │                 Program.cs (MainAsync)                        │ ║
║  │                                                               │ ║
║  │  Stage 1 ──► Stage 2 ──► Stage 3 ──► Stage 4 ──► Stage 5    │ ║
║  │  PreFlight   PPT Rec    Jenkins     SSH/Bash    Evidence     │ ║
║  │                                                               │ ║
║  │  ◄──────────── RollbackManager (on any failure) ───────────► │ ║
║  └──────────────────────────────────────────────────────────────┘ ║
║                              │                                    ║
║                              ▼                                    ║
║  ┌──────────────────────────────────────────────────────────────┐ ║
║  │                    Helper Services                            │ ║
║  │                                                               │ ║
║  │  JenkinsClient ─── REST API calls to Jenkins                  │ ║
║  │  SshHelper ──────── SSH/SCP process execution                 │ ║
║  │  SshKeySetup ────── Key generation & deployment               │ ║
║  │  InputSimulator ─── Win32 keyboard/mouse automation           │ ║
║  │  NativeMethods ──── P/Invoke declarations (user32/kernel32)   │ ║
║  │  Evidence ────────── SHA256/SHA1 file hashing                 │ ║
║  │  ScriptBuilder ──── Auto-discovery & script generation        │ ║
║  │  WitnessScriptTracker ── Script caching by artifact hash      │ ║
║  │  LinuxPostBuild ─── Remote execution coordination             │ ║
║  │  PresentationManager ── PowerPoint COM automation             │ ║
║  │  AiService ──────── LLM client (Ollama/OpenAI/Azure/AWS/GH)   │ ║
║  └──────────────────────────────────────────────────────────────┘ ║
║                              │                                    ║
║                              ▼                                    ║
║  ┌──────────────────────────────────────────────────────────────┐ ║
║  │              External Integrations                            │ ║
║  │                                                               │ ║
║  │  ┌──────────┐  ┌──────────┐  ┌──────────┐  ┌──────────────┐ │ ║
║  │  │ Jenkins  │  │ OpenSSH  │  │ PowerPt  │  │   FFmpeg     │ │ ║
║  │  │ REST API │  │ SSH/SCP  │  │ COM API  │  │  (fallback)  │ │ ║
║  │  └──────────┘  └──────────┘  └──────────┘  └──────────────┘ │ ║
║  └──────────────────────────────────────────────────────────────┘ ║
╚═══════════════════════════════════════════════════════════════════╝
```

---

## 2. Pipeline Flow Diagram

```
    ┌─────────────────┐
    │   User clicks    │
    │  "Run Pipeline"  │
    └────────┬────────┘
             │
             ▼
    ┌─────────────────┐     FAIL    ┌────────────────┐
    │  STAGE 1        │────────────►│                │
    │  Pre-Flight     │             │                │
    │  Checks         │             │                │
    └────────┬────────┘             │                │
             │ PASS                 │                │
             ▼                      │                │
    ┌─────────────────┐     FAIL    │                │
    │  STAGE 2        │────────────►│                │
    │  Open PPT &     │             │  ROLLBACK      │
    │  Start Recording│             │  MANAGER       │
    └────────┬────────┘             │                │
             │ OK                   │  • Stop PPT    │
             ▼                      │    recording   │
    ┌─────────────────┐     FAIL    │  • Close PPT   │
    │  STAGE 3        │────────────►│  • Delete      │
    │  Jenkins Build  │             │    Jenkins     │
    │  Trigger+Monitor│             │    build       │
    └────────┬────────┘             │  • Clean Linux │
             │ SUCCESS              │    folder      │
             ▼                      │  • Delete      │
    ┌─────────────────┐     FAIL    │    local dir   │
    │  STAGE 4        │────────────►│                │
    │  SSH Script     │             │                │
    │  Execution      │             │                │
    └────────┬────────┘             └────────────────┘
             │ OK
             ▼
    ┌─────────────────┐
    │  STAGE 5        │
    │  Evidence Writer │
    │  Hashes+Manifest│
    └────────┬────────┘
             │
             ▼
    ┌─────────────────┐
    │   SUCCESS       │
    │   Evidence      │
    │   Package Ready │
    └─────────────────┘
```

---

## 3. Data Flow Diagram

```
┌──────────────┐       HTTP/REST        ┌──────────────┐
│              │◄──────────────────────►│              │
│   Windows    │   Build trigger,       │   Jenkins    │
│   Workstation│   Console streaming,   │   Server     │
│              │   Artifact download    │              │
│  WitnessBuild│                        └──────────────┘
│  Application │
│              │       SSH/SCP          ┌──────────────┐
│              │◄──────────────────────►│              │
│              │   Key deploy,          │   Linux      │
│              │   Script upload,       │   Host       │
│              │   Script execution,    │              │
│              │   Evidence download    │              │
│              │                        └──────────────┘
│              │
│              │       COM Interop      ┌──────────────┐
│              │◄──────────────────────►│              │
│              │   Slide creation,      │  PowerPoint  │
│              │   Start/stop record,   │  Application │
│              │   Video export         │              │
│              │                        └──────────────┘
│              │
│              │       Win32 P/Invoke   ┌──────────────┐
│              │◄──────────────────────►│              │
│              │   Window focus,        │  Windows OS  │
│              │   Input simulation,    │  (user32.dll │
│              │   Screen metrics       │  kernel32.dll│
│              │                        │              │
└──────────────┘                        └──────────────┘
         │
         ▼
┌──────────────────────────────────────────────────────┐
│                    LOCAL DISK                          │
│                                                       │
│  {SysdevBase}/runs/{RunId}/                           │
│  ├── witness.pptx        ← Presentation + video       │
│  ├── manifest.json       ← Run metadata                │
│  ├── jenkins/                                          │
│  │   ├── console.log     ← Build log (text)            │
│  │   ├── console.jsonl   ← Build log (structured)      │
│  │   ├── build_info.json ← Jenkins API response         │
│  │   └── artifacts/      ← Downloaded build artifacts   │
│  ├── scripts/                                           │
│  │   ├── witness_script.sh ← Generated/custom script    │
│  │   ├── postbuild_stdout.log                            │
│  │   ├── postbuild_stderr.log                            │
│  │   └── ssh_exit_code.txt                               │
│  ├── security/                                           │
│  │   └── sha256sums.txt  ← Integrity hashes             │
│  ├── media/                                              │
│  │   └── recording.mp4   ← Screen capture video          │
│  └── linux/                                              │
│      └── witness/        ← Evidence from Linux           │
└──────────────────────────────────────────────────────┘
```

---

## 4. Component Responsibility Matrix

| Component | File(s) | Responsibility | External Dependency |
|-----------|---------|---------------|-------------------|
| **Entry Point** | Program.cs | STA thread, pipeline orchestration, directory setup | None |
| **Configuration** | Settings.cs, SettingsLoader.cs | Load config from JSON + env vars, data model | Microsoft.Extensions.Configuration |
| **UI** | SettingsForm.cs, SettingsForm.resx | Tabbed settings form, job browser, SSH test | Windows Forms |
| **Pre-Flight** | Stage1_PreFlightChecker.cs | Validate connectivity, SSH keys, download scripts | Jenkins API, SSH |
| **Recording** | Stage2_PresentationManager.cs, PresentationManager.cs | PowerPoint COM control, screen recording | PowerPoint COM, FFmpeg |
| **Build** | Stage3_JenkinsBuildRunner.cs, JenkinsClient.cs | Trigger, monitor, stream logs, download artifacts | Jenkins REST API |
| **SSH Execution** | Stage4_ConsoleScriptRunner.cs, SshHelper.cs, LinuxPostBuild.cs | Script generation, upload, terminal execution | OpenSSH, SCP |
| **Evidence** | Stage5_EvidenceWriter.cs, Evidence.cs | Hash computation, manifest writing | System.Security.Cryptography |
| **Rollback** | RollbackManager.cs | Clean up all stages on failure | Jenkins API, SSH |
| **SSH Keys** | SshKeySetup.cs | Key generation, detection, deployment | OpenSSH (ssh-keygen) |
| **Input Control** | InputSimulator.cs, NativeMethods.cs | Keyboard/mouse simulation, window management | Win32 API (P/Invoke) |
| **Script Gen** | ScriptBuilder.cs, ScriptDefinition.cs | Auto-discover services, generate flat bash scripts | SSH |
| **Script Cache** | WitnessScriptTracker.cs | Track scripts by artifact hash, reuse when possible | Local file I/O |

---

## 5. Technology Stack Detail

### Runtime & Framework
| Technology | Version | Purpose |
|-----------|---------|---------|
| .NET | 8.0 | Application runtime |
| C# | 11+ | Programming language |
| Windows Forms | .NET 8 | UI framework |
| Target OS | Windows 10.0.19041+ | Minimum Windows version |

### NuGet Dependencies (Total: 4)
| Package | Version | Purpose |
|---------|---------|---------|
| Microsoft.Extensions.Configuration | 8.0.0 | Configuration abstraction |
| Microsoft.Extensions.Configuration.Json | 8.0.0 | JSON file config provider |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 8.0.0 | Env var config provider |
| Microsoft.Extensions.Configuration.FileExtensions | 8.0.0 | File-based config support |

### COM Interop (No NuGet — system references)
| Library | Version | Purpose |
|---------|---------|---------|
| Microsoft.Office.Interop.PowerPoint | 2.12 | PowerPoint automation |
| Office | 2.8 | Core Office object model |

### System Libraries (Built-in .NET)
| Namespace | Purpose |
|-----------|---------|
| System.Net.Http | Jenkins REST API calls |
| System.Net.Sockets | TCP connectivity testing |
| System.Security.Cryptography | SHA256, SHA1 hashing |
| System.Text.Json | JSON parsing/serialization |
| System.Diagnostics | Process execution (SSH, SCP, FFmpeg) |
| System.Runtime.InteropServices | P/Invoke for Win32 |

### External Tools (Process execution)
| Tool | Purpose | Source |
|------|---------|--------|
| ssh | Remote command execution | Windows OpenSSH or Git Bash |
| scp | File transfer | Windows OpenSSH or Git Bash |
| ssh-keygen | SSH key generation | Windows OpenSSH or Git Bash |
| FFmpeg | Fallback screen recording | Optional, in PATH or bundled |

### Win32 APIs (P/Invoke)
| DLL | Function | Purpose |
|-----|----------|---------|
| user32.dll | SetForegroundWindow | Bring window to front |
| user32.dll | FindWindow | Find window by title |
| user32.dll | GetForegroundWindow | Get active window |
| user32.dll | ShowWindow | Maximize/minimize |
| user32.dll | GetSystemMetrics | Screen dimensions |
| user32.dll | SendInput | Keyboard/mouse simulation |
| kernel32.dll | GetConsoleWindow | Get console window handle |

---

## 6. AI / LLM Layer

WitnessBuild includes an integrated, optional AI layer (`AiService.cs`) supporting 6 providers and 5 AI agents, with automatic fallback to deterministic regex/SSH paths. AI is advisory-only — it never blocks the pipeline.

> **Full reference:** see [FEATURES.md § 13 — AI / LLM Integration](../FEATURES.md#13-ai--llm-integration-implemented) for providers, agents, fallback chain, configuration schema, AI Agent tab UI (Setup Guide, Ask AI chatbot), risks/mitigations and roadmap.

Architectural notes specific to this layer:

- Implemented with raw `System.Net.Http.HttpClient` — **zero new NuGet packages**
- AWS Bedrock SigV4 signing uses `System.Security.Cryptography` (built-in)
- All AI methods return `null` on failure, so the deterministic 5-stage pipeline is unaffected
- Local/air-gapped option: Ollama provider (`http://localhost:11434`)
- **Smart push-folder fallback**: `FindPushFolderAsync` uses the LLM to locate the correct push folder from a raw `ls -R` remote listing when regex and script parsing fail — a best-effort helper within push-folder discovery, not a separate agent

## 7. Security Architecture

```
┌──────────────────────────────────────────────────────────┐
│                    Authentication                         │
│                                                           │
│  Jenkins ──── Basic Auth (username + API token)           │
│               + CSRF Crumb Token                          │
│                                                           │
│  SSH ──────── ED25519 key-based auth                      │
│               (RSA/ECDSA fallback)                        │
│               Password only for initial key deployment    │
│                                                           │
│  Config ───── appsettings.json (local)                    │
│               + WITNESS_* environment variables           │
└──────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────┐
│                    Data Integrity                         │
│                                                           │
│  SHA256 ───── Every file in evidence bundle hashed        │
│  SHA1 ─────── Per-service checksums on Linux              │
│  MP4 ─────── File header validation (ftyp atom)           │
│  Manifest ─── JSON metadata with timestamps               │
│  Immutable ── Evidence files not modified after creation  │
└──────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────┐
│                    Supply Chain                           │
│                                                           │
│  4 NuGet packages ── All Microsoft.Extensions.*           │
│  No 3rd-party SDKs ── SSH via system OpenSSH              │
│  No cloud APIs ────── All processing local                │
│  No telemetry ─────── No data sent externally             │
└──────────────────────────────────────────────────────────┘
```

---

## 8. Configuration Hierarchy

```
Priority (highest to lowest):
┌────────────────────────────────────┐
│  1. Environment Variables          │  WITNESS_JENKINS_URL, etc.
│     (WITNESS_* prefix)            │
├────────────────────────────────────┤
│  2. appsettings.json              │  Saved by SettingsForm
│     (local file)                  │
├────────────────────────────────────┤
│  3. Built-in Defaults             │  Hardcoded in Settings.cs
│     (code constants)              │
└────────────────────────────────────┘

Key Configuration Sections:
├── Jenkins: URL, User, Token, JobFolder, JobName, Branch
├── PPT: Slide1Title, Slide2Title, Slide3Title, subtitles
├── PptDesign: FontFamily, FontSize, AccentColor, BackgroundColor, TextColor
├── SSH: Host, User, KeyPath, PushFolder
├── Script: CustomPath, PostCommands, HashExtensions
├── Timeouts: BuildTimeout, SshTimeout, HttpTimeout
└── Paths: SysdevBase, RunsDir, ScriptsDir
```

---

*Generated: April 2026 | WitnessBuild v1.0*