# WitnessBuild — Frequently Asked Questions (FAQ)

---

## General Questions

### Q1: What is WitnessBuild?
**A:** WitnessBuild is a Windows desktop application that automates the entire software build witness process. It triggers Jenkins builds, records the screen via PowerPoint, executes post-build scripts on Linux servers over SSH, collects all artifacts/logs, and generates a cryptographically verifiable evidence bundle — all with a single click.

### Q2: What problem does WitnessBuild solve?
**A:** In regulated industries, build witnessing is a compliance requirement. Traditionally, it requires physical presence or manual screen-sharing sessions, manual screenshot collection, and manual hash verification. WitnessBuild automates all of this into a repeatable, tamper-evident process that takes minutes instead of hours.

### Q3: Who is the target audience?
**A:** 
- **Build Engineers** — automating their witness workflow
- **Quality Assurance / Compliance Teams** — verifying build integrity
- **Auditors** — reviewing evidence packages
- **DevOps / Release Engineers** — integrating with CI/CD pipelines

### Q4: What operating systems does WitnessBuild support?
**A:** WitnessBuild runs on **Windows 10 (build 19041+)** or later. It requires .NET 8.0 runtime and Microsoft PowerPoint installed on the same machine. The remote build targets can be Linux servers accessed via SSH.

### Q5: Does WitnessBuild require an internet connection?
**A:** It requires network access to the Jenkins server and the Linux host(s). The core 5‑stage pipeline does not depend on any cloud service. The optional **AI Agent** feature (Tab 5) can be configured to use external LLM providers (OpenAI, Azure OpenAI, AWS Bedrock, GitHub Copilot) **or** a fully local provider (Ollama) for air‑gapped environments. AI is best‑effort and never blocks the pipeline; selecting `Provider = None` disables it entirely. WitnessBuild does not emit any telemetry.

---

## Architecture & Technology

### Q6: What technologies does WitnessBuild use?
**A:**
- **.NET 8.0** with C# 11+ (Windows Forms for UI)
- **Jenkins REST API** for build management
- **OpenSSH / SCP** for Linux server communication
- **PowerPoint COM Interop** for screen recording and presentation
- **FFmpeg** (optional fallback) for screen recording
- **Win32 API (P/Invoke)** for window management and input simulation
- **System.Security.Cryptography** for SHA256/SHA1 hashing
- **Microsoft.Extensions.Configuration** for settings management

### Q7: Does WitnessBuild use any AI or machine learning models?
**A:** **Yes** — WitnessBuild includes a fully integrated, optional AI layer (`AiService.cs`) supporting 6 providers (Ollama, OpenAI, Azure OpenAI, AWS Bedrock, GitHub Copilot, None) and 5 AI agents (Script Parser, Build Failure Diagnosis, Evidence Summarizer, Recovery Advisor, Witness Script Generator). A **smart push‑folder fallback** (`FindPushFolderAsync`) also lets the LLM locate the correct push folder from a raw `ls -R` remote listing when regex and script parsing fail — a best‑effort helper within push‑folder discovery, not a separate agent.

AI is **best‑effort and advisory** — the core 5‑stage pipeline remains fully deterministic. If AI fails or is set to `None`, regex and SSH fallbacks always work.

> For the full AI provider matrix, agent list, fallback chain, configuration schema, setup guide and chatbot details, see **[FEATURES.md § 13 — AI / LLM Integration](../FEATURES.md#13-ai--llm-integration-implemented)**.

### Q8: Why only 4 NuGet packages?
**A:** This is a deliberate design choice:
1. **Reduced supply chain risk** — fewer external dependencies = fewer potential vulnerabilities
2. **Easier auditing** — compliance teams can verify 4 packages quickly
3. **Self-contained** — uses built-in .NET libraries, Windows OpenSSH, and PowerPoint COM instead of third-party SDKs
4. **All 4 packages are from Microsoft** (Microsoft.Extensions.Configuration family) — trusted publisher

### Q9: Why use PowerPoint for screen recording instead of OBS or other tools?
**A:** 
- PowerPoint is typically already installed on enterprise Windows machines
- It provides native screen recording without additional software installation
- The recorded video is embedded directly in the presentation file
- It produces a self-contained evidence package (PPTX + video in one file)
- FFmpeg serves as an automatic fallback if PowerPoint recording isn't available

### Q10: How does the COM Interop work with PowerPoint?
**A:** WitnessBuild uses the Microsoft.Office.Interop.PowerPoint COM library (v2.12) to programmatically control PowerPoint. It runs on an STA (Single-Threaded Apartment) thread for COM compatibility. Key operations include:
- Creating/modifying slides
- Starting/stopping screen recording (via ExecuteMso ribbon commands)
- Exporting embedded video to MP4
- Saving the presentation

### Q11: Why use P/Invoke (Win32 API) instead of a UI automation library?
**A:** Direct P/Invoke calls to user32.dll and kernel32.dll give precise control over:
- Window focus and z-order (SetForegroundWindow)
- Window state (maximize/minimize via ShowWindow)
- Screen dimensions (GetSystemMetrics)
- Keyboard input simulation (SendInput for Win+Shift+R)
This avoids large dependencies like UIAutomation or third-party tools.

---

## Pipeline & Workflow

### Q12: What are the 5 stages of the pipeline?
**A:**
| Stage | Name | Purpose |
|-------|------|---------|
| 1 | **Pre-Flight Checker** | Validate connectivity, directories, SSH keys, download scripts |
| 2 | **Presentation Manager** | Open PowerPoint, create slides, start screen recording |
| 3 | **Jenkins Build Runner** | Trigger build, stream logs, download artifacts |
| 4 | **Console Script Runner** | Generate and execute witness scripts on Linux via SSH |
| 5 | **Evidence Writer** | Hash all files, write manifest, stop recording, export video |

### Q13: How long does a typical WitnessBuild run take?
**A:** It depends on the Jenkins build duration:
- **Pre-flight checks**: 2-5 minutes
- **Recording setup**: 1-2 minutes
- **Jenkins build**: 5 minutes to several hours (depends on the project)
- **SSH script execution**: 5-30 minutes
- **Evidence writing**: 1-2 minutes
- **Total**: Typically 15-60 minutes, but the Jenkins build can extend this significantly

### Q14: What happens if a stage fails?
**A:** WitnessBuild performs **automatic rollback** of everything:
1. Stop PowerPoint recording (if active)
2. Close PowerPoint without saving
3. Stop the Jenkins build (if running) and delete it
4. Delete the remote Linux directory via SSH
5. Delete the local run directory (with retry logic for locked files)

All rollback steps are best-effort — one failure doesn't prevent the others from executing.

### Q15: What is the "typewriter effect"?
**A:** During SSH script execution (Stage 4), commands are typed character-by-character (default: 20ms per character, configurable in the PPT Slides tab along with pre/post‑execution pauses) into a visible terminal window. This simulates live human execution so that the screen recording clearly shows each command being entered. This is a compliance requirement — auditors need to see what was actually executed, and rapid clipboard-paste would be illegible in the video.

### Q16: What is Auto-Discovery?
**A:** Instead of requiring users to manually list service names and paths, WitnessBuild can SSH into the Linux server and automatically:
1. Traverse the push folder directory structure
2. Detect numbered service folders (e.g., `470005948_ServiceName`)
3. Identify deliverable files (tar.gz, tgz, iso)
4. Generate flat, explicit bash commands for each service
5. Include per-service SHA1 checksums

This means no hardcoded configuration is needed — the tool adapts to whatever is deployed.

### Q17: Why are generated scripts "flat" with no loops?
**A:** Flat scripts (explicit commands, no for-loops or variables) are used for **auditability**. Regulatory auditors reviewing the evidence can read each command directly without needing to mentally trace loop iterations or variable expansions. Each line clearly states what file was checked and what operation was performed.

---

## Jenkins Integration

### Q18: Which Jenkins features are supported?
**A:**
- Freestyle and Pipeline jobs
- Multibranch pipelines with dynamic branch selection
- Folder hierarchy navigation (recursive)
- Build triggering with parameters (SCRIPT parameter)
- CSRF crumb token handling
- Real-time console log streaming (progressive text API)
- Artifact download (full tree)
- Build stop and deletion (for rollback)
- Configurable build timeout (default: 2 hours)

### Q19: How does WitnessBuild authenticate with Jenkins?
**A:** Basic Authentication with username + API token. Credentials are encoded in Base64 and sent in the Authorization header. Additionally, CSRF protection is handled by requesting a crumb token before POST operations.

### Q20: Can WitnessBuild work with other CI/CD systems (Azure DevOps, GitHub Actions, GitLab)?
**A:** Currently, WitnessBuild is designed specifically for Jenkins. However, the architecture is modular — the JenkinsBuildRunner stage could be replaced with an equivalent for other CI systems. This is a potential future enhancement.

---

## SSH & Linux

### Q21: How does SSH key management work?
**A:** WitnessBuild handles SSH keys automatically:
1. Checks for existing keys (ed25519, RSA, ECDSA) in `~/.ssh/`
2. If no key exists, generates a new ed25519 key via `ssh-keygen`
3. Tests connection with the key
4. If connection fails, prompts for password and deploys the public key
5. Supports both Windows OpenSSH and Git Bash SSH

### Q22: Does WitnessBuild support password-based SSH?
**A:** SSH keys are the primary authentication method. Passwords are only used during initial SSH key deployment (to copy the public key to the server). After setup, all operations use key-based authentication.

### Q23: What SSH operations does WitnessBuild perform?
**A:**
- **SCP upload**: Script files from Windows → Linux
- **SSH execute**: Bash script execution with output capture
- **SCP recursive download**: Evidence folders from Linux → Windows
- **SSH commands**: Directory creation, service discovery, file listing

---

## Evidence & Security

### Q24: What is included in the evidence bundle?
**A:**
```
RunDir/
├── witness.pptx          — Presentation with embedded video
├── manifest.json         — Run metadata (RunId, build info, timestamps)
├── jenkins/
│   ├── console.log       — Full build log
│   ├── console.jsonl     — Structured log (line-by-line JSON)
│   ├── build_info.json   — Jenkins API build metadata
│   └── artifacts/        — All downloaded build artifacts
├── scripts/
│   ├── witness_script.sh — Executed witness script
│   └── postbuild logs    — stdout, stderr, exit code
├── security/
│   └── sha256sums.txt    — SHA256 hashes of ALL files
├── media/
│   └── recording.mp4     — Exported screen recording
└── linux/
    └── witness/          — Evidence downloaded from Linux
```

### Q25: How is evidence integrity verified?
**A:** 
1. **SHA256 hashing**: Every file in the evidence bundle is hashed and recorded in `sha256sums.txt`
2. **Manifest**: `manifest.json` contains RunId, job path, build number, result, duration, and timestamps
3. **Immutability**: Once evidence is collected, files are not modified
4. **MP4 validation**: The recorded video's file header is verified (ftyp atom check)
5. **Per-service SHA1**: Linux evidence includes per-service checksums

To verify: recompute SHA256 hashes and compare against `sha256sums.txt`. Any mismatch indicates tampering.

### Q26: Can evidence be digitally signed?
**A:** Currently, WitnessBuild generates SHA256 hashes but does not apply digital signatures (PKI certificates). This is a planned future enhancement. However, the SHA256 hash file can be independently signed using external tools (e.g., GPG, signtool).

### Q27: Are credentials stored securely?
**A:** 
- Jenkins credentials can be provided via environment variables (`WITNESS_*`) instead of the config file
- SSH uses key-based authentication (private key protected by OS file permissions)
- No credentials are embedded in the evidence output
- `appsettings.json` is local to the workstation

---

## Configuration & Setup

### Q28: How do I configure WitnessBuild?
**A:** Three methods (in priority order):
1. **Settings Form UI** — tabbed interface with Jenkins, PPT, SSH, and Script tabs
2. **appsettings.json** — JSON configuration file (auto-saved by the form)
3. **Environment variables** — `WITNESS_JENKINS_URL`, `WITNESS_SSH_HOST`, etc.

Environment variables override JSON settings. JSON settings override defaults.

### Q29: What are the minimum requirements to run WitnessBuild?
**A:**
- Windows 10 (build 19041+)
- .NET 8.0 runtime
- Microsoft PowerPoint (any version with screen recording support)
- Network access to Jenkins server
- SSH access to Linux host(s)
- OpenSSH client (built into modern Windows) or Git Bash

### Q30: Can I customize the PowerPoint slides?
**A:** Yes. All slide content and visual design is configurable via the PPT Slides tab:
- Title slide text, subtitle, timestamp format
- Build-in-progress slide content
- Thank you slide content
- Placeholder variables: `{RunId}`, `{BuildNumber}`, `{Result}`, `{Duration}`, etc.
- **Slide Theme**: 9 presets (Dark Navy, Midnight, Charcoal, Ocean Blue, Forest Green, Burgundy, Slate, Light, Classic White) or Custom
- **Font Family**: Choose from 8 fonts (Segoe UI, Calibri, Arial, Consolas, etc.)
- **Title Font Size**: 18–54 (subtitle auto-scales to 50%)
- **Color Pickers**: Slide background, title color, subtitle color — with a live preview panel
- Theme presets auto-apply colors; clicking any color swatch switches to Custom mode

---

## Troubleshooting

### Q31: What if PowerPoint recording fails?
**A:** WitnessBuild has a dual-mode recording system:
1. **Primary**: PowerPoint native screen recording (Win+Shift+R)
2. **Fallback**: FFmpeg with GDI screen grab (`gdigrab` input)

If PowerPoint recording is unavailable (e.g., older Office version), FFmpeg is used automatically. FFmpeg must be in the system PATH or bundled with the application.

### Q32: What if the Jenkins build times out?
**A:** The build timeout is configurable (`BuildTimeoutSeconds`, default: 7200 seconds = 2 hours). If exceeded, the pipeline aborts and triggers full rollback (delete the Jenkins build, clean up remote folders, etc.). Increase the timeout for long-running builds.

### Q33: What if SSH connection fails mid-pipeline?
**A:** The pre-flight check (Stage 1) validates SSH connectivity before the pipeline starts. If SSH fails during execution (Stage 4), the full rollback is triggered. Common issues:
- SSH key not deployed → Run SSH setup again
- Linux host unreachable → Check network/firewall
- SSH timeout → Increase timeout in settings

### Q34: Can I re-run a failed pipeline?
**A:** Yes. After rollback completes, simply click "Run Pipeline" again. The rollback ensures no leftover artifacts from the failed run. A new RunId (timestamp-based) is generated for each run.

### Q35: How do I verify the video recording is valid?
**A:** WitnessBuild validates the MP4 file automatically by checking for the `ftyp` atom in the file header. If validation fails, the pipeline reports a warning. You can also open the `.pptx` file and play the embedded video, or open the exported `.mp4` file directly.

---

## Performance & Scalability

### Q36: Can WitnessBuild run multiple pipelines simultaneously?
**A:** Currently, WitnessBuild is designed for single-pipeline execution (one build witness at a time). This is because:
- PowerPoint COM Interop requires exclusive access
- Screen recording captures the full screen
- Window focus management is global

For parallel builds, run multiple instances on separate machines or VMs.

### Q37: How much disk space does an evidence bundle require?
**A:** It depends on the build:
- **Minimal run**: ~50-100 MB (logs + small artifacts + video)
- **Typical run**: 200 MB - 1 GB (with build artifacts and video)
- **Large run**: 1-5 GB (many artifacts, long video recording)

The video recording is the largest component. Jenkins artifacts and Linux evidence vary by project.

### Q38: Can WitnessBuild be integrated into a CI/CD pipeline?
**A:** WitnessBuild is currently a Windows desktop application that requires a GUI (for PowerPoint and screen recording). It cannot run headless. However, it could be triggered from a CI/CD pipeline on a Windows agent with a desktop session (RDP or interactive logon).

---

## Comparison & Alternatives

### Q39: How does WitnessBuild compare to manual build witnessing?
**A:**
| Aspect | Manual Witnessing | WitnessBuild |
|--------|------------------|-------------|
| **Time** | 2-4 hours per build | 15-60 minutes (automated) |
| **Consistency** | Varies by person | 100% reproducible |
| **Evidence** | Screenshots + notes | Video + hashes + manifest |
| **Integrity** | No cryptographic proof | SHA256 per file |
| **Rollback** | Manual cleanup | Automatic full rollback |
| **Error Risk** | Human error | Automated with validation |

### Q40: Is WitnessBuild open source?
**A:** [Your answer here — depends on your organization's policy]

---

## Advanced Questions

### Q41: How does the script caching (WitnessScriptTracker) work?
**A:** WitnessBuild tracks generated witness scripts by computing the SHA256 hash of the source artifact (e.g., `make-papush.sh`). If the same artifact is used in a subsequent run, the previously generated script is reused without re-running auto-discovery. This saves time on SSH traversal. Scripts are stored in `witness_scripts.json`.

### Q42: Can I provide a custom bash script instead of using auto-discovery?
**A:** Yes. The Settings Form supports a `CustomScriptPath` setting in `appsettings.json` pointing to your own bash script. Placeholder variables like `{RunId}`, `{BuildNumber}`, and `{PushFolder}` are replaced at runtime. You can also add post-commands that execute after the main script. See [FEATURES.md § 7](../FEATURES.md#7-script-generation--discovery) for the full discovery/generation flow.

### Q43: What file types are tracked for checksums?
**A:** By default, the auto-discovery looks for files matching these extensions:
- `.tar.gz`
- `.tgz`
- `.iso`

This is configurable via the `HashExtensions` setting. You can add any file patterns needed for your build outputs.

### Q44: How does WitnessBuild handle network interruptions?
**A:** 
- **Jenkins API**: 30-second HTTP timeout with error reporting
- **SSH/SCP**: Configurable timeout (default 120s)
- **Build monitoring**: Progressive polling with backoff
- If the connection is lost during a long-running build, the build continues on Jenkins. WitnessBuild will timeout and trigger rollback, but the Jenkins build itself may complete. You can use the "Fallback Build Number" feature to reference that build in a new run.

### Q45: Can WitnessBuild work behind a corporate proxy?
**A:** WitnessBuild uses .NET's `HttpClient` for Jenkins API calls, which respects system proxy settings. SSH connections go through the system's OpenSSH client, which can be configured via `~/.ssh/config` for proxy support (ProxyCommand).

---

## AI Integration Details

> WitnessBuild includes a fully integrated, optional AI layer (`AiService.cs`). The complete details — supported providers, all 5 AI agents, automatic fallback chain, configuration schema, AI Agent tab UI, Setup Guide, Ask‑AI chatbot, risks/mitigations and roadmap — live in **[FEATURES.md § 13](../FEATURES.md#13-ai--llm-integration-implemented)**.
>
> Quick recap:
> - **6 providers**: Ollama, OpenAI, Azure OpenAI, AWS Bedrock, GitHub Copilot, None
> - **5 agents**: Script Parser, Build Failure Diagnosis, Evidence Summarizer, Recovery Advisor, Witness Script Generator
> - **Smart push‑folder fallback**: `FindPushFolderAsync` finds the push folder from a raw `ls -R` listing when regex and script parsing fail (best‑effort helper, not a separate agent)
> - **Best‑effort**: every AI call falls back to regex/SSH; the deterministic 5‑stage pipeline never depends on AI
> - **Zero new NuGet packages** — raw `HttpClient` + `System.Security.Cryptography` (SigV4 for Bedrock)

---

*Last updated: April 2026*