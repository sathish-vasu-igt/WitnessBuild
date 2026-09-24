# WitnessBuild - PowerPoint Presentation Script

> **Total Slides: 21 | Estimated Duration: 25-30 minutes**

---

## SLIDE 1: Title Slide

### Visual
- **Title**: WitnessBuild
- **Subtitle**: Automated Build Witness & Evidence Collection Platform
- **Tagline**: "Trust Every Build. Prove Every Deployment."
- **Logo/Image**: Build pipeline icon + shield/checkmark icon
- **Footer**: Presented by [Your Name] | [Date] | [Team/Organization]

---

## SLIDE 2: Agenda

### Content
1. The Problem We Solve
2. What is WitnessBuild?
3. Key Features Overview
4. Architecture & Design
5. Technology Stack
6. 5-Stage Pipeline Deep Dive
7. Auto-Discovery Engine
8. Evidence & Cryptographic Integrity
9. PowerPoint Screen Recording
10. Rollback & Reliability
11. User Interface
12. Design Decisions & Security
13. AI-Powered Intelligence (Implemented)
14. What's Next — Future Roadmap
15. Q&A

---

## SLIDE 3: The Problem We Solve

### Visual: Pain points diagram (before WitnessBuild)

### Content
**Before WitnessBuild:**
- Manual build witnessing required physical presence or screen sharing
- No standardized evidence collection process
- No cryptographic proof of build integrity
- Build artifacts could be tampered with post-build
- Manual SSH execution lacked audit trails
- No automated video recording of build process
- Compliance teams had no verifiable chain of evidence

**The Cost:**
- Hours of manual effort per build witness session
- Risk of audit failure due to incomplete evidence
- No reproducible, tamper-evident build records

---

## SLIDE 4: What is WitnessBuild?

### Visual: High-level overview diagram

### Content
**WitnessBuild** is a Windows desktop application that automates the entire software build witness process:

- **Triggers** Jenkins builds programmatically
- **Records** the entire process via PowerPoint screen capture
- **Executes** post-build scripts on Linux servers via SSH
- **Collects** all artifacts, logs, and checksums
- **Generates** cryptographic evidence (SHA256 hashes + manifest)
- **Packages** everything into a single verifiable evidence bundle

> **One Click → Complete Auditable Evidence Package**

---

## SLIDE 5: Key Features at a Glance

### Visual: Feature icons grid (2x4 or 3x3)

| Feature | Description |
|---------|-------------|
| **5-Stage Automated Pipeline** | Pre-flight → Recording → Jenkins Build → SSH Execution → Evidence |
| **Screen Recording** | PowerPoint native recording with FFmpeg fallback |
| **Jenkins Integration** | Job browsing, build triggering, real-time log streaming |
| **SSH Automation** | Key management, script upload, typewriter-effect execution |
| **Auto-Discovery** | Automatic detection of services and deliverables on Linux |
| **Cryptographic Evidence** | SHA256 hashing of all files + JSON manifest |
| **Full Rollback** | Automatic cleanup of all artifacts on failure |
| **Minimal Dependencies** | Only 4 NuGet packages — leverages built-in Windows APIs |

---

## SLIDE 6: Architecture Overview

### Visual: Architecture diagram (boxes and arrows)

```
┌─────────────────────────────────────────────────────────┐
│                    WitnessBuild Application              │
│                    (.NET 8.0 / Windows Forms)            │
├──────────┬──────────┬──────────┬──────────┬─────────────┤
│ Stage 1  │ Stage 2  │ Stage 3  │ Stage 4  │  Stage 5    │
│PreFlight │ PPT Rec  │ Jenkins  │ SSH/Bash │  Evidence   │
│ Checker  │ Manager  │  Build   │ Scripts  │  Writer     │
├──────────┴──────────┴──────────┴──────────┴─────────────┤
│              Helper Layer                                │
│  JenkinsClient │ SshHelper │ InputSimulator │ Evidence   │
├─────────────────────────────────────────────────────────┤
│              External Integrations                       │
│  Jenkins API │ SSH/SCP │ PowerPoint COM │ FFmpeg         │
└─────────────────────────────────────────────────────────┘
```

---

## SLIDE 7: Technology Stack

### Visual: Technology logos with version numbers

### Content

| Layer | Technology | Purpose |
|-------|-----------|---------|
| **Runtime** | .NET 8.0 (C# 11+) | Core application framework |
| **UI** | Windows Forms | Settings & configuration interface |
| **Build Server** | Jenkins REST API | Build triggering, monitoring, artifact download |
| **Remote Execution** | OpenSSH / SCP | Linux server communication |
| **Screen Recording** | PowerPoint COM Interop | Native screen capture with video export |
| **Fallback Recording** | FFmpeg (gdigrab) | Alternative screen capture |
| **Configuration** | Microsoft.Extensions.Configuration | JSON + env variable config |
| **Hashing** | System.Security.Cryptography | SHA256 / SHA1 integrity verification |
| **Window Control** | Win32 API (P/Invoke) | Window focus, minimize, screen metrics |
| **Keyboard/Mouse** | SendInput API | Automated UI interaction |

### Dependency Philosophy
> **Only 4 NuGet packages** — all for configuration.
> Everything else uses built-in .NET, Windows, and system tools.

---

## SLIDE 8: Stage 1 — Pre-Flight Checks

### Visual: Checklist with green checkmarks

### Content
**Purpose:** Validate everything before the long-running pipeline begins.

**Checks Performed:**
1. ✅ Output directories writable
2. ✅ Jenkins server connectivity (HTTP GET /api/json)
3. ✅ Download `make-papush*.sh` from last successful build
4. ✅ SSH key exists (generate ed25519 if missing)
5. ✅ SSH key deployed to Linux host
6. ✅ Linux server reachable (TCP :22)
7. ✅ Remote run directory created

**If any check fails → Pipeline aborts with clear error message**

---

## SLIDE 9: Stage 2 — PowerPoint Recording

### Visual: Screenshot of PowerPoint with recording overlay

### Content
**How Recording Works:**
1. Launch PowerPoint via COM Interop
2. Create title slide with witness metadata (RunId, timestamps)
3. Maximize PowerPoint to full screen
4. Trigger native screen recording (Win+Shift+R)
5. Auto-select full screen area via mouse drag simulation
6. Minimize console window — recording captures everything

**Dual-Mode Recording:**
- **Primary**: PowerPoint native recording → embedded video → MP4 export
- **Fallback**: FFmpeg with GDI screen grab (ultra-low latency)

**Result:** Complete video proof of the entire build process

---

## SLIDE 10: Stage 3 — Jenkins Build

### Visual: Jenkins pipeline flow diagram

### Content
**Build Lifecycle:**
1. **Trigger**: POST to Jenkins with SCRIPT parameter + CSRF crumb
2. **Queue**: Monitor queue item until executor assigned
3. **Monitor**: Real-time console log streaming (progressive text API)
4. **Record**: Open build console in browser (captured on video)
5. **Collect**: Download all build artifacts
6. **Log**: Save console.log + console.jsonl + build_info.json

**Smart Features:**
- Recursive job/folder browsing with multibranch pipeline support
- Dynamic branch selection
- Configurable build timeout (default: 2 hours)
- Automatic artifact discovery and download

---

## SLIDE 11: Stage 4 — SSH Script Execution

### Visual: Terminal screenshot with green-on-black text

### Content
**What Happens:**
1. Generate witness bash script (auto-discovered or custom)
2. Upload script to Linux host via SCP
3. Open visible SSH terminal (green-on-black for video clarity)
4. Execute script with **typewriter effect** (default 20 ms per character + configurable pre/post pauses)
5. Download all evidence files back via SCP

**Why Typewriter Effect?**
- Simulates live human execution
- Every command visible in the recorded video
- Compliance requirement: demonstrate what was actually executed
- Configurable speed (default 20 ms/char, plus configurable pre/post-execution pauses)

---

## SLIDE 12: Auto-Discovery Engine

### Visual: Folder tree showing service discovery

### Content
**Problem:** Build outputs are spread across complex folder hierarchies.

**Solution:** Automatic SSH-based service discovery:
```
LinuxPushFolder/
├── 470005948_ServiceA/
│   ├── v1.0/
│   │   ├── Image/       ← tar.gz, iso files
│   │   └── Src/         ← source archives
│   └── v2.0/
│       └── Image/
├── 470005949_ServiceB/
│   └── v1.0/
│       └── Iso Image/   ← alternative naming
```

**Auto-Discovery:**
- SSH traversal of arbitrary folder structure
- Detect numbered folder naming conventions
- Identify deliverable files (tar.gz, tgz, iso)
- Generate flat, explicit bash commands (no loops)
- SHA1 checksums per service

> **No hardcoded service names required**

---

## SLIDE 13: Stage 5 — Evidence Writer

### Visual: Evidence package folder structure

### Content
**Final Evidence Bundle:**
```
RunDir/
├── witness.pptx          (Presentation + embedded video)
├── manifest.json         (Complete run metadata)
├── jenkins/
│   ├── console.log       (Full build log)
│   ├── console.jsonl     (Structured log)
│   ├── build_info.json   (Jenkins API metadata)
│   └── artifacts/        (All downloaded artifacts)
├── scripts/
│   ├── witness_script.sh (Executed script)
│   └── postbuild logs    (stdout, stderr, exit code)
├── security/
│   └── sha256sums.txt    (Cryptographic hashes of ALL files)
├── media/
│   └── recording.mp4     (Exported video)
└── linux/
    └── witness/          (Remote evidence downloaded)
```

**Manifest includes:** RunId, JobPath, BuildNumber, Result, Duration, Timestamps

---

## SLIDE 14: Cryptographic Integrity

### Visual: Hash chain / integrity verification diagram

### Content
**How We Prove Integrity:**

1. **SHA256 Hashing**: Every file in the evidence bundle is hashed
2. **Manifest**: JSON file with complete metadata + timestamps
3. **Immutable Evidence**: Once collected, files are not modified
4. **SHA1 Checksums**: Per-service checksums generated on Linux
5. **MP4 Validation**: Video file header verified (ftyp atom)

**Example sha256sums.txt:**
```
a3b4c5d6...  jenkins/console.log
e7f8g9h0...  scripts/witness_script.sh
i1j2k3l4...  media/recording.mp4
m5n6o7p8...  witness.pptx
```

> **Tamper-evident**: Any modification changes the hash

---

## SLIDE 15: Rollback & Reliability

### Visual: Rollback flow diagram

### Content
**If anything fails, WitnessBuild cleans up everything:**

| What Gets Cleaned | How |
|---|---|
| **PowerPoint recording** | Stop recording, close without saving |
| **Jenkins build** | Stop build (if running) + delete build |
| **Remote Linux files** | SSH: rm -rf {RemoteRunDir} |
| **Local run directory** | Delete with retry logic (3 attempts) |

**Design Principles:**
- Every rollback step is **best-effort** (one failure doesn't block others)
- **Directory lock retry**: 3 attempts with 2-second delay
- **Timeout protection**: All HTTP (30s), builds (configurable), SSH (120s)
- **Connection testing**: TCP + SSH echo test before execution

---

## SLIDE 16: User Interface — Settings Form

### Visual: Screenshot or mockup of SettingsForm (5 tabs)

### Content
**Tabbed Configuration Interface (5 tabs, maximized on launch):**

| Tab | Configuration |
|-----|--------------|
| **Jenkins / General** | URL, credentials, recursive job picker, branch picker, sysdev directory, build timeout |
| **PPT Slides** | Slide titles/subtitles, **slide design** (theme, font, colors), timing & timeout spinners |
| **SSH / Run Pipeline** | Host, user, key, remote dest dir, Test SSH, 📂 Fetch Dirs, ▶ **Run on Linux**, script preview |
| **File Copy** | 3-stage copy: Configure → Discover services (DataGridView with categories) → Execute SCP/local copy |
| **AI Agent** | LLM provider config (6 providers), 🧪 Test Connection, 📖 Setup Guide, 💬 Ask AI chatbot |

**Slide Design Controls (PPT Slides tab):**
| Setting | Description |
|---------|-------------|
| Slide Theme | 9 presets: Dark Navy, Midnight, Charcoal, Ocean Blue, Forest Green, Burgundy, Slate, Light, Classic White (or Custom) |
| Font Family | 8 fonts: Segoe UI, Segoe UI Light, Calibri, Arial, Consolas, Verdana, Tahoma, Trebuchet MS |
| Title Font Size | 18–54 (subtitle auto-scales to 50%) |
| Color Pickers | Background, Title, Subtitle — with **live preview panel** |

**Timing & Timeout Spinners (PPT Slides tab):** SSH timeout, SCP timeout, Jenkins HTTP/poll, FFmpeg FPS/stop, recording start delay, slide hold, typewriter char delay & pauses — all NumericUpDown controls.

**Smart Features:**
- Recursive Jenkins job browser (folder + multibranch support)
- Live SSH connection test with time/OS/uptime feedback
- Dynamic branch loading from selected job
- Auto-save settings to `appsettings.json`
- Environment variable overrides (`WITNESS_*`)
- The ▶ **Run on Linux** button drives the complete 5-stage pipeline from Tab 3

---

## SLIDE 17: Design Decisions & Trade-offs

### Visual: Decision matrix or comparison table

### Content
| Decision | Rationale |
|----------|-----------|
| **Minimal NuGet packages (4)** | Reduce supply chain risk, fewer vulnerabilities |
| **COM Interop for PowerPoint** | Native recording quality, no external tools needed |
| **OpenSSH process execution** | Available on all modern Windows, no SSH library needed |
| **Flat script generation** | Readability for auditors (no loops, no variables) |
| **STA Thread model** | Required for COM/PowerPoint, elegant async handling |
| **Win32 P/Invoke** | Direct window control without third-party automation tools |
| **Character-by-character typing** | Compliance: demonstrate actual execution in video |
| **SHA256 + SHA1 dual hashing** | SHA256 for integrity, SHA1 for legacy Linux toolchain |

---

## SLIDE 18: Security Considerations

### Visual: Security shield icons

### Content
**Authentication:**
- Jenkins: Basic Auth with Base64 encoding + CSRF crumb tokens
- SSH: ED25519 key-based authentication (RSA/ECDSA fallback)
- Password-based SSH key deployment (initial setup only)

**Data Protection:**
- SHA256 cryptographic hashing of all evidence files
- Immutable evidence bundles
- No secrets stored in plain text (credentials via env vars)

**Supply Chain:**
- Only 4 NuGet packages from Microsoft
- No third-party SDKs
- Built-in Windows tools (OpenSSH, PowerPoint)

---

## SLIDE 19: AI-Powered Intelligence (Implemented)

### Visual: AI architecture diagram showing 6 providers + 5 agents

### Content

**AI Is Now Built In — 6 Providers, 5 Agents, Zero NuGet Packages**

WitnessBuild includes a lightweight AI layer (`AiService.cs`) using raw `HttpClient` calls. No AI SDKs or NuGet packages were added.

**Supported AI Providers:**
| # | Provider | Deployment | Cost |
|---|----------|-----------|------|
| 1 | **Ollama** | Local (localhost:11434) | Free |
| 2 | **OpenAI** | Cloud API | Pay-per-use |
| 3 | **Azure OpenAI** | Azure cloud | Enterprise billing |
| 4 | **AWS Bedrock** | AWS cloud (SigV4 signing) | Pay-per-use |
| 5 | **GitHub Copilot** | GitHub Models API | Free tier available |
| 6 | **None** | Disabled | Free |

**5 AI Agents — What They Do:**
| Agent | Trigger | Result |
|-------|---------|--------|
| **Script Parser** | Regex fails to find push folder | Extracts `{ pushFolder, services[] }` from any shell script |
| **Build Failure Diagnosis** | Jenkins build fails | Root cause analysis + recommended fix |
| **Evidence Summarizer** | Build succeeds | `ai_summary.md` — auditor-friendly report |
| **Recovery Advisor** | Any pipeline stage fails | Step-by-step recovery actions |
| **Witness Script Generator** | Service discovery finds 0 services | Generates complete witness bash script |

**Smart Fallback (not a separate agent):** `FindPushFolderAsync` lets the LLM locate the correct push folder from a raw `ls -R` remote listing when both regex and script parsing fail — keeping discovery automatic on any repo layout.

**Key Design Principle:** AI is **best-effort and advisory**. If AI fails or is disabled, the pipeline continues via regex/SSH fallback. The core 5-stage pipeline remains fully deterministic.

**Built-In User Experience:**
| Feature | Description |
|---------|-------------|
| **📖 Setup Guide** | Provider-specific step-by-step API key instructions (changes per provider) |
| **💬 Ask AI Chatbot** | Interactive help — ask any question about WitnessBuild settings & usage |
| **🤖 Test Connection** | One-click validation of AI provider connectivity |
| **Quick Questions** | Pre-built buttons for common topics (SSH, pipeline, API keys, troubleshooting) |

---

## SLIDE 20: What's Next — Future Roadmap

### Visual: Roadmap timeline

### Content (Remaining Enhancements)

**Recently Completed:**
- ✅ **AI Integration** — 6 providers, 5 agents, zero NuGet packages
- ✅ **AI Script Parsing** — replaces fragile regex with LLM understanding
- ✅ **Build Failure Diagnosis** — AI-powered root cause analysis
- ✅ **Evidence Summarization** — auto-generated `ai_summary.md` reports
- ✅ **AI Witness Script Generation** — fallback when service discovery fails
- ✅ **📖 Setup Guide** — provider-specific API key generation instructions
- ✅ **💬 AI Chatbot** — built-in help assistant for WitnessBuild questions

**Near-Term:**
- **Replace FFmpeg** — use Windows.Graphics.Capture API (zero third-party dependency)
- **Digital signatures** — sign evidence bundles with PKI certificates

**Mid-Term:**
- **Azure DevOps / GitHub Actions integration** — beyond Jenkins
- **Build failure prediction** — ML model trained on historical data

**Long-Term (Optional):**
- **Shared AI service** — extract AI capabilities into reusable API for other tools
- **Web dashboard** — centralized evidence viewing
- **Natural language queries** — RAG over evidence archives
- **Compliance templates** — ISO 27001, SOC 2, FDA 21 CFR Part 11

---

## SLIDE 21: Thank You & Q&A

### Visual: Contact information + project links

### Content
**Thank you!**

- **Application**: WitnessBuild v1.0
- **Platform**: .NET 8.0 / Windows Forms
- **Contact**: [Your Email]
- **Repository**: [Your Repo URL]

> "Trust Every Build. Prove Every Deployment."

**Questions?**

---
