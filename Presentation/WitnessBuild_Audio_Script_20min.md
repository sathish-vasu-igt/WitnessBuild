# WitnessBuild — 20-Minute Talk + Demo (Speaker Notes)

> **Total: 20 minutes** = ~12 min narration · ~6 min live demo · ~2 min Q&A
> **Companion deck:** [WitnessBuild_PPT_Script.md](WitnessBuild_PPT_Script.md)
> **Long version (25–30 min):** [WitnessBuild_Audio_Script.md](WitnessBuild_Audio_Script.md)

> **Pacing tips**
> - Keep a clock visible — narration **must** end at the 12-minute mark.
> - For each section, the bracketed time is the **slide change cue**, not a hard limit.
> - If you're behind by minute 8, skip the *Architecture* and *Design Decisions* slides and jump straight to the demo.

---

## [SLIDE 1 — Title] ⏱ 0:30

Good [morning/afternoon]. Today I'll walk you through **WitnessBuild** — a Windows tool that turns the 1–2 hour manual build-witness ritual into a single click, and produces a cryptographically verifiable evidence package any auditor can trust. I'll keep it tight: about 12 minutes of slides, then a live run, then questions.

---

## [SLIDE 3 — The Problem] ⏱ 1:00

Today, witnessing a regulated build means someone watches a screen share for hours, takes screenshots, SSHs into Linux, computes checksums by hand, and writes a report. It's slow, inconsistent, and the evidence — screenshots — can be doctored. There's no cryptographic proof.

*[Skip Slide 2 agenda — say the agenda in one breath instead.]*

---

## [SLIDE 4 — What is WitnessBuild?] ⏱ 1:00

WitnessBuild is a Windows desktop app. One click triggers Jenkins, opens PowerPoint and starts recording, SSHs into Linux to verify the deployed artifacts, downloads everything, hashes it, and produces an evidence bundle: a `witness.pptx` with the embedded video, full Jenkins logs, all artifacts, SHA‑256 hashes, and a JSON manifest. If anything fails, **everything** rolls back automatically — Jenkins build deleted, remote folder cleaned, local files removed.

---

## [SLIDES 5 + 7 — Features & Tech Stack — combined] ⏱ 1:30

A few highlights up front:

- **Five-stage pipeline** — pre-flight, recording, Jenkins, SSH execution, evidence — with full rollback.
- **PowerPoint native screen recording**, with FFmpeg as automatic fallback.
- **Auto-discovery** of Linux services and artifacts — no hardcoded service lists.
- **Typewriter effect** so each command is readable in the recording.
- **Cryptographic SHA‑256 hashes** on every file plus a JSON manifest.

Built on .NET 8, Windows Forms, COM Interop for PowerPoint, and Windows OpenSSH for Linux. Only **4 NuGet packages** — all from Microsoft, all in the `Microsoft.Extensions.Configuration` family. Fewer dependencies means a smaller audit surface.

---

## [SLIDES 8–13 — Pipeline Walkthrough] ⏱ 4:00

Now the 5 stages — one minute each, pace yourself.

**Stage 1 — Pre-flight.** We validate everything *before* committing to a long-running pipeline: directories writable, Jenkins reachable, SSH key present (we generate an ED25519 key if missing and deploy it), Linux reachable on port 22, remote run folder created. Any failure → abort cleanly.

**Stage 2 — PowerPoint and recording.** We open PowerPoint via COM Interop, build a title slide, maximize, and trigger native screen recording with `Win+Shift+R`. From this point, every pixel on screen is captured. If PowerPoint recording isn't available, we fall back to FFmpeg with `gdigrab`. The video ends up embedded in the `.pptx` and also exported to MP4.

**Stage 3 — Jenkins build.** We POST to Jenkins (with CSRF crumb), poll the queue until an executor picks up the build, open the build console in a browser so it's visible in the recording, and stream the progressive console log into both `console.log` and `console.jsonl`. Artifacts are downloaded preserving their directory structure.

**Stage 4 — SSH script execution.** This is where the auto-discovery kicks in. We SSH in, find the push folder, traverse it to discover services and their artifacts, and generate a **flat, explicit** bash script — no loops, no variables — so any auditor can read it line by line. The script runs in a maximized green-on-black terminal with a typewriter effect: each character at 20 ms, with a 1-second pause before execution and 2 seconds after. That's a deliberate compliance choice — bulk-pasted commands aren't legible on video.

**Stage 5 — Evidence.** We add a Thank You slide, stop the recording, wait for the video to finalize, and export to MP4. Then we SHA‑256 every file in the run directory into `sha256sums.txt` and write `manifest.json` with the run ID, job, build number, result, duration, and timestamps. The whole bundle is self-contained.

---

## [SLIDE 15 — Rollback] ⏱ 0:45

Reliability matters because a half-completed run is worse than no run. On any failure: PowerPoint stops without saving, the Jenkins build is stopped and **deleted with the next-build-number reset**, the remote Linux folder is `rm -rf`'d, and the local run directory is removed. Every step is best-effort — one cleanup failing doesn't block the others.

---

## [SLIDE 16 — Settings UI] ⏱ 0:45

The settings form has 5 tabs — **Jenkins/General**, **PPT Slides** (with the slide design picker — 9 themes, 8 fonts, color pickers, live preview, plus all the timing spinners), **SSH / Run Pipeline** (host, key, the ▶ Run on Linux button), **File Copy** (a 3-stage discover-and-copy workflow for distributing evidence), and **AI Agent**. Settings are auto-saved to `appsettings.json` and overridable via `WITNESS_*` environment variables.

---

## [SLIDE 19 — AI Layer] ⏱ 1:30

Last piece — and the one we're proudest of — **AI is built in.** We support 6 providers — Ollama for air-gapped, OpenAI, Azure OpenAI, AWS Bedrock with full SigV4 signing, GitHub Copilot, or None. **Zero new NuGet packages** were added; it's all raw `HttpClient`.

There are 5 AI agents: **Script Parser** (extracts push folder + services from any shell script when regex fails), **Build Failure Diagnosis** (analyzes the Jenkins console log and gives root cause + fix), **Evidence Summarizer** (writes an `ai_summary.md` for auditors), **Recovery Advisor** (step-by-step fix actions on pipeline failures), and **Witness Script Generator** (creates a complete witness bash script when service discovery returns zero). There's also a **smart push-folder fallback** — when the Script Parser can't pin down the push folder, the AI locates it from a raw `ls -R` listing, so discovery stays automatic on any repo layout (a best-effort helper, not a separate agent).

The critical principle: **AI is best-effort and advisory.** Every AI call has a deterministic regex/SSH fallback. The 5-stage core pipeline never depends on AI. The AI tab also has a 📖 Setup Guide that adapts to the selected provider, and a 💬 Ask AI chatbot pre-loaded with WitnessBuild knowledge so users can ask "How do I set up SSH?" right inside the tool.

---

## [TRANSITION TO DEMO] ⏱ 0:15

That's the architecture. Let me show you what it actually looks like.

*[Switch to running app. Aim to start demo no later than minute 12.]*

---

## 🎬 LIVE DEMO ⏱ 6:00

> **Pre-flight before the talk:** app launched and parked on Tab 1, Jenkins credentials saved, SSH key already deployed, a small Jenkins job (~2 min build) selected, a previous successful `sysdev/runs/<ts>/` folder open in another window, a previous `witness.pptx` open and ready to scrub.

### Demo path A — *if you have a working Jenkins + Linux* (preferred)

| Time | Action | Talking point |
|------|--------|---------------|
| 0:00 – 0:30 | Walk through the 5 tabs at a glance | "Everything you saw on the slide is here." |
| 0:30 – 1:00 | Tab 5 (AI Agent) → click 🧪 Test → ask the chatbot one question | Shows AI is wired up |
| 1:00 – 1:15 | Tab 3 → click ▶ Run on Linux | "From here it's hands-off." |
| 1:15 – 4:30 | **Let it run live.** Talk over it: pre-flight checks, PowerPoint opening, recording starts, Jenkins triggered, console streaming, SSH typewriter | Highlight the typewriter effect — auditors can *read* the screen |
| 4:30 – 5:30 | Open the resulting `sysdev/runs/<ts>/` — point at `witness.pptx`, `manifest.json`, `security/sha256sums.txt`, `jenkins/`, `media/` | "Self-contained, tamper-evident, ready to archive." |
| 5:30 – 6:00 | Open the `witness.pptx`, scrub the embedded video | "This is the evidence. One file, anyone can play it." |

### Demo path B — *if Jenkins/Linux is unavailable* (fallback)

| Time | Action | Talking point |
|------|--------|---------------|
| 0:00 – 1:00 | Walk through the 5 tabs and the slide design preview | UI tour |
| 1:00 – 2:00 | Tab 5 → 📖 Setup Guide → switch providers → 💬 Ask AI → ask "How does the pipeline work?" | Shows AI layer end-to-end |
| 2:00 – 4:00 | Open a **previous successful** `sysdev/runs/<ts>/` folder | Walk through every artifact: PPTX, manifest, hashes, console.log/jsonl, scripts, media |
| 4:00 – 5:30 | Open `witness.pptx` from the previous run, play the embedded video | "This is the actual evidence the previous run produced." |
| 5:30 – 6:00 | Open `manifest.json` and `sha256sums.txt` side by side | "Recompute any hash. Mismatch = tamper." |

---

## [SLIDES 20–21 — Roadmap & Close] ⏱ 0:45

Quickly: AI is shipped. Near-term we want to replace FFmpeg with the built-in `Windows.Graphics.Capture` API and add PKI-signed evidence bundles. Mid-term: Azure DevOps and GitHub Actions support, and ML-based build-failure prediction. Longer-term: a shared AI service, a web dashboard, RAG over evidence archives.

To wrap up — WitnessBuild collapses a 1–2 hour manual ritual into a single click, with **video + cryptographic proof**, full rollback on failure, AI as an optional assistant, and only 4 NuGet packages of dependencies.

Thank you.

---

## Q&A ⏱ ~2:00

> Refer to [WitnessBuild_FAQ.md](WitnessBuild_FAQ.md) for prepared answers. Most likely audience questions:
>
> - **"What if PowerPoint isn't installed?"** → FFmpeg fallback runs automatically.
> - **"What about non-Jenkins CI?"** → On the roadmap (Azure DevOps, GitHub Actions). Architecture is modular.
> - **"Can it run headless / in CI?"** → No — the desktop app is required because video evidence is the strongest compliance proof. A Windows agent with an interactive session works.
> - **"Is AI required?"** → No. Set provider to `None` and the pipeline is fully deterministic.
> - **"Where does the AI key go?"** → Tab 5 → API Key field; saved to `appsettings.json`. Use Ollama for fully local/air-gapped.

---

## SPEAKER CHEAT-SHEET (printable)

```
0:00  Title              0:30
0:30  Problem            1:00
1:30  What is it         1:00
2:30  Features + Tech    1:30
4:00  Pipeline (5)       4:00
8:00  Rollback           0:45
8:45  UI                 0:45
9:30  AI Layer           1:30
11:00 Transition         0:15
11:15 Wait, demo soon    --
12:00 ── DEMO STARTS ──
18:00 Roadmap + Close    0:45
18:45 ── Q&A ──
20:00 STOP
```

> If you're at minute 9 and only on Stage 3, **drop Stage 5 narration** (just say "and Stage 5 hashes everything and writes the manifest") and skip Slide 15 (Rollback). Stay on time for the demo.
