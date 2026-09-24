# WitnessBuild — Presentation Audio Script (Speaker Notes)

> **Total Duration: ~25-30 minutes**
> **Style: Professional, conversational, confident**
> **Audience: Technical managers, compliance teams, developers, auditors**

---

## [SLIDE 1 — Title Slide] ⏱ 1 minute

*[Pause, let the audience settle]*

Good [morning/afternoon] everyone. Thank you for joining this session.

Today, I'm going to walk you through **WitnessBuild** — an automated build witness and evidence collection platform that we've built to solve a very real problem in regulated software delivery.

By the end of this presentation, you'll understand how WitnessBuild can take a process that typically takes 1 to 2 hours of manual effort and compress it down to a single click — while producing a cryptographically verifiable evidence package that any auditor can trust.

Let's dive in.

---

## [SLIDE 2 — Agenda] ⏱ 30 seconds

Here's what we'll cover today. We'll start with the problem, move through the architecture and technology stack, do a deep dive into the 5-stage pipeline, discuss evidence integrity, and then — if time permits — we'll do a live demo.

I'll keep questions for the end, but feel free to raise your hand if something needs immediate clarification.

---

## [SLIDE 3 — The Problem We Solve] ⏱ 2 minutes

Let me paint the picture of what build witnessing looks like today — before WitnessBuild.

Imagine you're a build engineer. A compliance team says: "We need a witnessed build of this product." What does that mean?

It means someone — a quality engineer, an auditor, or a designated witness — needs to **watch** the build happen. They need to verify that the right source code was used, the right build commands were executed, and the output artifacts match what's expected.

In practice, this involves:
- Setting up a screen sharing session or physically sitting next to the build machine
- Manually triggering the build in Jenkins
- Waiting — sometimes for hours — while the build runs
- Taking screenshots at key moments
- SSH-ing into a Linux server to verify the deployed artifacts
- Manually computing checksums and comparing them
- Writing up a report with all this evidence

**The problems with this approach are obvious:**
- It's tedious and error-prone
- Evidence quality varies from person to person
- There's no cryptographic proof — screenshots can be doctored
- If something goes wrong, cleanup is manual
- It takes 2 to 4 hours of focused human attention

WitnessBuild eliminates all of this.

---

## [SLIDE 4 — What is WitnessBuild?] ⏱ 2 minutes

So what is WitnessBuild?

In one sentence: **WitnessBuild is a Windows application that automates the entire build witness process — from triggering the build to collecting tamper-evident evidence — with a single click.**

Here's the flow at a high level:

1. You configure your Jenkins job, your Linux host, and your settings through a simple UI
2. You click "Run Pipeline"
3. WitnessBuild opens PowerPoint and starts recording your screen
4. It triggers the Jenkins build and streams the console log in real time
5. While recording, it SSHs into the Linux server and executes verification scripts
6. It collects all build artifacts, logs, and checksums
7. It stops the recording, exports the video, and generates a complete evidence package with SHA256 hashes

The output is a single directory containing:
- A PowerPoint file with an embedded video of the entire process
- Complete Jenkins build logs
- All build artifacts
- Cryptographic hashes of every file
- A JSON manifest with run metadata

**If anything fails at any point**, WitnessBuild automatically rolls back everything — deletes the Jenkins build, cleans up the Linux server, removes local files. No orphaned artifacts. Clean state.

---

## [SLIDE 5 — Key Features] ⏱ 1.5 minutes

Let me highlight the key features quickly.

**Five-Stage Automated Pipeline** — the entire process is broken into logical stages that execute in sequence, with full rollback on failure.

**Screen Recording** — we use PowerPoint's native screen recording capability, with FFmpeg as an automatic fallback. The video is embedded right in the presentation.

**Jenkins Integration** — we support folder hierarchies, multibranch pipelines, build parameters, real-time log streaming, and artifact download. All through Jenkins' REST API — no plugins needed on the Jenkins side.

**SSH Automation** — including automatic SSH key generation and deployment, script upload, and — this is unique — a **typewriter effect** where commands are typed character by character so the video clearly shows each step.

**Auto-Discovery** — the tool can SSH into your Linux server and automatically discover which services were deployed, their folder structures, and their artifacts. No hardcoded service lists needed.

**Cryptographic Evidence** — SHA256 hashes of every file, plus a JSON manifest. Tamper-evident by design.

And perhaps most impressively — **we achieve all this with only 4 NuGet packages**, all from Microsoft. No heavy SDKs, no third-party libraries.

---

## [SLIDE 6 — Architecture Overview] ⏱ 2 minutes

Let's look at how the application is structured.

At the top, we have the **entry point** — `Program.cs` — which orchestrates the 5-stage pipeline on an STA thread. STA — Single-Threaded Apartment — is required for COM interop with PowerPoint.

Below that, we have the **5 stage classes**, each responsible for one phase of the pipeline:
- PreFlightChecker validates everything before we start
- PresentationManager handles PowerPoint and recording
- JenkinsBuildRunner triggers and monitors the build
- ConsoleScriptRunner handles SSH execution
- EvidenceWriter collects hashes and writes the manifest

Supporting these stages is a **helper layer**:
- `JenkinsClient` — REST API communication
- `SshHelper` — SSH and SCP process execution
- `InputSimulator` — keyboard and mouse automation via Win32 SendInput
- `Evidence` — SHA256 file hashing

And at the bottom, our **external integrations**:
- Jenkins REST API for build management
- Windows OpenSSH for Linux communication
- PowerPoint COM for recording
- FFmpeg as a fallback recorder

The `RollbackManager` sits across all stages — if any stage throws an exception, it cleans up everything that was done before.

The key architectural insight here is **minimal dependencies**. We use what Windows already provides — OpenSSH, PowerPoint, Win32 APIs — instead of pulling in heavy third-party libraries.

---

## [SLIDE 7 — Technology Stack] ⏱ 1.5 minutes

Let's talk technology.

We're built on **.NET 8.0** with **C# 11**. The UI is Windows Forms — straightforward, no web frameworks, no Electron overhead.

For Jenkins, we use the **REST API directly** — no Jenkins client SDK. HTTP requests with Basic Auth and CSRF crumb handling.

For SSH, we use **Windows OpenSSH** — it's built into Windows 10 and later. We execute `ssh` and `scp` as processes. This means no SSH library dependency.

For recording, **PowerPoint COM Interop** gives us native screen recording at full quality. We control it programmatically — starting recording, stopping it, embedding the video, exporting to MP4.

For window management, **Win32 P/Invoke** — direct calls to `user32.dll` for window focus, minimize, maximize, and screen dimensions.

And here's the part I'm most proud of: **our entire NuGet dependency list is just 4 packages** — all `Microsoft.Extensions.Configuration` variants. That's it. Four packages. Everything else is built-in .NET or Windows APIs.

Why does this matter? In a compliance-focused tool, **fewer dependencies means fewer attack vectors**, fewer things to audit, and fewer things that can break.

---

## [SLIDE 8 — Stage 1: Pre-Flight Checks] ⏱ 1.5 minutes

Stage 1 is all about **validating the environment before we commit** to a potentially long-running pipeline.

We check seven things:
1. Can we write to the output directories?
2. Can we reach the Jenkins server?
3. Can we download the `make-papush` script from the last successful build?
4. Do we have an SSH key? If not, we generate one — ed25519 by default.
5. Is the SSH key deployed to the Linux host? If not, we deploy it.
6. Can we reach the Linux server on port 22?
7. Can we create the remote run directory?

If **any** of these checks fail, we stop immediately with a clear error message. We don't waste 30 minutes into a build only to discover SSH isn't working.

The SSH key management is particularly elegant — we check for existing keys across multiple formats, generate if needed, test the connection, and deploy the public key automatically. The user only needs to provide a password once during initial setup.

---

## [SLIDE 9 — Stage 2: PowerPoint Recording] ⏱ 2 minutes

Stage 2 is where the recording magic happens.

We launch PowerPoint via COM Interop, create a title slide with the witness metadata — the run ID, the timestamp, the witness name — and then save the presentation.

Next, we maximize PowerPoint to full screen and trigger its native screen recording. Under the hood, we're sending a `Win+Shift+R` keystroke via the Win32 SendInput API. Then we simulate a mouse drag across the full screen to select the recording area.

Once recording starts, we minimize the console window. From this point on, **everything that appears on screen is captured** — the Jenkins console, the SSH terminal, browser windows, everything.

If PowerPoint's recording isn't available — maybe it's an older Office version — we automatically fall back to **FFmpeg** using the `gdigrab` input device. Same result, different engine.

At the end of the pipeline, we stop recording with `Win+Shift+Q`, wait for the video to be embedded in the presentation, and then export it to MP4. We even validate the MP4 file header to make sure it's not corrupted.

**The result is a complete, unedited video of the entire build witness process** — from the first Jenkins trigger to the last checksum verification.

---

## [SLIDE 10 — Stage 3: Jenkins Build] ⏱ 2 minutes

Stage 3 is the core — the actual build.

We start by triggering the build via Jenkins REST API. We POST to the `buildWithParameters` endpoint with a SCRIPT parameter pointing to the `make-papush` script. We handle CSRF protection by requesting a crumb token first.

Jenkins returns a queue item. We poll the queue until an executor picks up the build and gives us a build number.

At that point, we do several things in parallel:
- We open the Jenkins console in the browser — so it's visible in the recording
- We add a "Build In Progress" slide to PowerPoint with the build number, URL, and timestamps
- We start streaming the console log using Jenkins' progressive text API

The log streaming is clever — we use the `start` parameter to only fetch new content since our last request. Each chunk is appended to `console.log` and also written line-by-line to `console.jsonl` for structured analysis.

Once the build completes, we capture the result — SUCCESS, FAILURE, UNSTABLE — and download all build artifacts.

The build timeout is configurable, defaulting to 2 hours. If exceeded, we abort and trigger rollback.

---

## [SLIDE 11 — Stage 4: SSH Script Execution] ⏱ 2 minutes

Stage 4 is where we verify what was actually deployed on the Linux server.

First, we generate a witness bash script. If auto-discovery is enabled, we SSH into the server and traverse the push folder to find all services, their versions, and their artifacts. We generate a flat script — no loops, no variables — where every command is explicit. This is important for auditors who need to read the script and understand exactly what was executed.

Next, we upload the script via SCP and open a visible SSH terminal. The terminal is configured with green-on-black text for visual clarity in the video.

Here's the unique part: the script is executed with a **typewriter effect**. Each character is typed individually — by default 20 milliseconds per character, with a one-second pause before execution and a two-second pause after, all configurable from the PPT Slides tab. Why? Because the screen is being recorded. We want auditors watching the video to see each command being typed and executed in real time. A bulk paste would be a blur — the typewriter effect makes it readable.

After execution, we download all evidence files from the Linux server back to the local machine via SCP recursive download.

---

## [SLIDE 12 — Auto-Discovery Engine] ⏱ 1.5 minutes

The auto-discovery engine deserves its own callout because it solves a significant pain point.

In many organizations, build outputs are organized in complex folder hierarchies — numbered folders, versioned subdirectories, multiple naming conventions for image folders.

Instead of requiring users to configure a list of services, WitnessBuild SSHs into the server and **discovers them automatically**. It traverses the push folder, identifies service folders by their naming patterns, finds deliverable files like tar.gz and iso files, and generates per-service verification commands including SHA1 checksums.

The generated script is completely flat and explicit. Every `ls`, every `sha1sum`, every `cd` is written out for the specific path. An auditor reading the script can follow exactly what was verified.

And here's the smart part — we cache discovered scripts. If the same build artifact is used again (same SHA256 hash), we reuse the previously generated script without re-running SSH discovery. This saves significant time on repeated builds.

---

## [SLIDE 13 — Stage 5: Evidence Writer] ⏱ 1.5 minutes

Stage 5 wraps everything up.

First, we add a "Thank You" slide to the PowerPoint with the build result, duration, and completion time. Then we stop the recording, wait for the video to embed, and export it to MP4.

Next comes the evidence collection:
- We compute SHA256 hashes of every file in the run directory
- We write these hashes to `sha256sums.txt`
- We generate `manifest.json` with complete run metadata

The manifest includes the run ID, Jenkins job path, build number, build result, duration, and start/end timestamps. It's a machine-readable summary of everything that happened.

The final output is a single directory — self-contained, tamper-evident, ready for archival or audit review.

---

## [SLIDE 14 — Cryptographic Integrity] ⏱ 1 minute

A word on integrity verification.

Every file in the evidence bundle — every log, every artifact, every script, the video, the presentation — has its SHA256 hash computed and recorded.

To verify the evidence hasn't been tampered with, anyone can recompute the hashes and compare them against `sha256sums.txt`. Any discrepancy means something was modified.

On the Linux side, we generate SHA1 checksums per service for compatibility with existing toolchains.

And the MP4 video is validated by checking for the `ftyp` atom in the file header — a quick sanity check that the file isn't corrupted.

This isn't just good practice — it's a compliance requirement. Cryptographic integrity is what separates our evidence from screenshots and manual notes.

---

## [SLIDE 15 — Rollback & Reliability] ⏱ 1 minute

Reliability is critical for a compliance tool. If the tool itself leaves behind orphaned builds or partial evidence, it defeats the purpose.

WitnessBuild has comprehensive rollback. If any stage fails:
- PowerPoint recording is stopped and closed without saving
- The Jenkins build is stopped and deleted from the server
- The remote Linux directory is cleaned up via SSH
- The local run directory is deleted with retry logic for locked files

Every rollback step is best-effort. If we can't delete the Jenkins build because the network is down, we still try to clean up Linux and local files.

We also have timeout protection at every level — 30 seconds for HTTP requests, configurable timeouts for builds, and 120 seconds for SSH operations.

---

## [SLIDE 16 — Settings Form UI] ⏱ 1 minute

The settings form is a **5-tab** interface — simple and focused, maximized on launch.

The **Jenkins / General tab** lets you configure the URL, credentials, browse the job path recursively (folders + multibranch), and pick the branch.

The **PPT Slides tab** lets you customize slide titles, subtitles, and content templates — plus a **Slide Design** section with 9 theme presets, font family, title font size, and color pickers for background, title, and subtitle. There's a live preview panel so you can see exactly how your witness slides will look. This tab also hosts all the **timing and timeout spinners** — SSH timeout, SCP timeout, Jenkins polling, FFmpeg framerate, slide hold, typewriter delays, and so on.

The **SSH / Run Pipeline tab** is where the action happens — host, user, SSH key, remote destination directory, Test SSH (which reports time, OS and uptime), Fetch Dirs to populate the destination dropdown, and the ▶ **Run on Linux** button that drives the whole 5-stage pipeline. There's also a script preview panel that shows the generated witness script before execution. A custom bash script can be supplied via `CustomScriptPath` in `appsettings.json` if auto-discovery isn't appropriate.

The **File Copy tab** is a 3-stage workflow for distributing evidence after a run: Configure (source from SSH, destination on Windows), Discover (a DataGridView that auto-categorizes services, installers, BOMs, media, scripts, evidence), and Execute (SCP for SSH items, `File.Copy` for local items, with a progress bar and error summary).

The **AI Agent tab** is the optional intelligence layer — 6 LLM providers, an API key field, Test Connection, a provider-specific Setup Guide, and a built-in Ask AI chatbot. We'll cover this in detail on the next slide.

Everything is saved to `appsettings.json`, and environment variables prefixed `WITNESS_` can override any setting for CI/CD integration.

---

## [SLIDE 17 — Design Decisions] ⏱ 1 minute

A few design decisions worth noting.

We chose **minimal dependencies** to reduce supply chain risk. In a compliance tool, every dependency is a potential audit finding.

We chose **COM Interop** for PowerPoint because it gives us native recording quality without requiring additional software.

We chose **flat script generation** because auditors can't trace loops and variables. Explicit commands are self-documenting.

And we chose **character-by-character typing** because compliance requires demonstrating that commands were actually executed — not just pasted from a script.

Every decision was made with audit readability and compliance traceability in mind.

---

## [SLIDE 18 — Security Considerations] ⏱ 1 minute

Security is built into the design.

Jenkins authentication uses Basic Auth with API tokens — never plain passwords. CSRF protection is handled via crumb tokens.

SSH uses ed25519 key-based authentication — the strongest standard key type. Passwords are only used for initial key deployment.

All evidence files are hashed with SHA256 for integrity verification.

And with only 4 NuGet packages — all from Microsoft — our supply chain attack surface is minimal.

---

## [SLIDE 19 — AI-Powered Intelligence] ⏱ 2.5 minutes

Now, let me show you something we're especially proud of: **WitnessBuild has a fully integrated AI layer.**

We support **6 AI providers** — Ollama for local/air-gapped environments, OpenAI, Azure OpenAI, AWS Bedrock with full SigV4 signing, and GitHub Copilot via the GitHub Models API. All using raw `HttpClient` calls — **zero new NuGet packages**.

There are **5 AI agents** built into the tool:

First, the **Script Parser**. Remember how `make-papush` is different for every repo? When our regex patterns can't find the push folder, the AI reads the entire shell script and extracts the push folder and service names. It understands shell script **semantics** — variable names, conditionals, expansions — regardless of naming conventions.

Second, the **Build Failure Diagnosis** agent. When a Jenkins build fails, the AI analyzes the last 200 lines of console output and gives you a root cause analysis with recommended fixes. No more scrolling through thousands of log lines.

Third, the **Evidence Summarizer**. After a successful build, it generates an `ai_summary.md` — an auditor-friendly report summarizing the entire evidence bundle.

Fourth, the **Recovery Advisor**. If any pipeline stage fails, the AI suggests step-by-step recovery actions based on the specific error.

Fifth, the **Witness Script Generator**. If service discovery finds zero services — maybe the folder structure is unexpected — the AI generates a complete witness bash script from the remote directory listing.

And there's a **smart touch** layered on top of these five: when even the Script Parser can't pin down the push folder, the AI falls back to reading a raw `ls -R` directory listing and locating the push folder directly — so discovery stays automatic on any repo layout. It's a best-effort helper, not a separate agent.

The critical design principle: **AI is best-effort and advisory**. If the AI provider is down, if the API key is missing, if the model returns garbage — the pipeline continues. Regex and SSH fallbacks always work. The core 5-stage pipeline stays **fully deterministic**.

To configure it, there's a new **Tab 5 — AI Agent** in the settings UI. Select your provider, paste your API key, click Test AI, and you're done. For GitHub Copilot, you just need a classic GitHub PAT with zero scopes — it's free.

And we've made onboarding easy. There's a **📖 Setup Guide** button that shows step-by-step instructions specific to whichever provider you've selected — exactly how to generate the API key, where to find it, what to paste. Plus there's a **💬 Ask AI** chatbot built right into the tab. Click it, and you can ask questions like "How do I set up SSH?" or "What does the pipeline do?" — and the AI answers using its knowledge of WitnessBuild. Quick question buttons are pre-built for the most common topics.

---

## [SLIDE 20 — Future Roadmap] ⏱ 1 minute

Looking ahead, our roadmap builds on what we've already delivered.

**We've completed** AI integration with 6 providers and 5 agents — script parsing, build failure diagnosis, evidence summarization, recovery suggestions, and witness script generation. All with zero new NuGet packages. We also added a **Setup Guide** with provider-specific API key instructions and a **built-in AI chatbot** so users can ask questions about the tool right from the settings panel.

**Near-term**, we want to replace FFmpeg with the built-in Windows.Graphics.Capture API to eliminate our only third-party dependency, and add digital signatures for tamper-proof evidence bundles.

**Mid-term**, we're looking at Azure DevOps and GitHub Actions integration alongside Jenkins, and ML-based build failure prediction from historical data.

**Longer-term**, if the demand is there, we can extract the AI capabilities into a shared service for other tools, build a web dashboard for centralized evidence viewing, and add natural language queries over evidence archives.

The current version is **production-ready** with AI intelligence built in.

---

## [SLIDE 21 — Thank You & Q&A] ⏱ 3-5 minutes

That brings us to the end. Let me recap:

**WitnessBuild** is a Windows desktop application that automates the build witness process with:
- A 5-stage pipeline with full rollback
- Screen recording via PowerPoint — the strongest form of evidence
- Jenkins build management with real-time log streaming
- SSH-based verification with auto-discovery and typewriter effect
- Cryptographic evidence collection (SHA256 hashing + manifest)

All with **only 4 NuGet packages** and a philosophy of minimal dependencies.

And with AI fully integrated — 6 providers, 5 agents, zero new packages — the script variation problem across multiple repos is solved. The tool works with any repository structure automatically.

Thank you for your time. I'm happy to take questions now.

*[Open Q&A — refer to FAQ document for prepared answers]*

---

## SPEAKER TIPS

1. **Pace yourself** — technical audiences appreciate clarity over speed
2. **Pause after each stage** to let it sink in
3. **Highlight the "only 4 NuGet packages"** point — it's memorable and impressive
4. **The typewriter effect** is a great talking point — explain the compliance reasoning
5. **If doing a live demo**, pre-configure settings and have a short Jenkins job ready (~2-3 minutes)
6. **For non-technical audiences**, focus on Slides 3, 4, 5, 13, 14 (problem, solution, features, evidence, integrity)
7. **For developer audiences**, focus on Slides 6, 7, 8-12, 17 (architecture, tech stack, pipeline details, design decisions)
8. **Anticipate questions about AI** — the answer: AI is fully implemented with 6 providers and 5 agents; core pipeline stays deterministic; AI is best-effort and advisory; zero NuGet packages added
9. **Anticipate questions about server-side** — desktop is the right choice because video evidence is the strongest compliance proof

---
