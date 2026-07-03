# WitnessBuild

> .NET 8 Windows Forms application that automates witness build evidence collection.
> Runs a 5‑stage pipeline: pre‑flight checks → PowerPoint screen recording → Jenkins build → SSH script execution on Linux → cryptographically verifiable evidence package.

For the complete feature list, see [FEATURES.md](FEATURES.md).
For architecture/presentation material, see [Presentation/](Presentation).

---

## Highlights

- **PowerPoint native screen recording** — no FFmpeg required (FFmpeg used only as automatic fallback)
- **End‑to‑end UI workflow** — single ▶ Run on Linux button drives the whole pipeline
- **Minimal dependencies** — only 4 NuGet packages (`Microsoft.Extensions.Configuration` family) + COM Interop + P/Invoke
- **Auto‑discovery** of Jenkins jobs/branches, push folders, and remote services
- **Witness scripts** with SHA‑1 per‑artifact hashes, generated and cached by artifact hash
- **AI‑optional** layer (Ollama, OpenAI, Azure OpenAI, AWS Bedrock, GitHub Copilot) — best‑effort, never blocks the pipeline
- **Rollback** — closes PowerPoint, deletes Jenkins build, resets next build number, cleans local + remote run dirs on failure
- **Evidence bundle** — `witness.pptx`, screen recording, console logs, build artifacts, witness script outputs, `manifest.json`, `sha256sums.txt`

---

## Requirements

| Requirement | Notes |
|---|---|
| Windows 10 19041+ | `net8.0-windows10.0.19041.0` target |
| .NET 8 SDK | Build/runtime |
| Microsoft PowerPoint | Required (COM Interop) |
| OpenSSH client | `ssh.exe`, `scp.exe` on PATH |
| SSH key auth to Linux | Auto‑detected from `~/.ssh/`; auto‑generated/deployed if missing |
| Jenkins access | URL + user + API token |

---

## Build

> ⚠️ Use **.NET Framework MSBuild**, not `dotnet build`. The PowerPoint COM Interop reference triggers MSB4803 with the .NET 8 SDK build.

```powershell
& 'C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe' WitnessBuild.sln /p:Configuration=Debug
```

Or open `WitnessBuild.sln` in Visual Studio 2022 and build.

---

## Run

```powershell
.\bin\Debug\net8.0-windows10.0.19041.0\WitnessBuild.exe
```

The Settings form opens maximized with five tabs:

| # | Tab | Purpose |
|---|---|---|
| 1 | **Jenkins / General** | Jenkins URL, credentials, recursive job picker, branch picker, sysdev directory |
| 2 | **PPT Slides** | Slide titles/subtitles, theme/font/colors, timing & timeout spinners |
| 3 | **SSH / Run Pipeline** | Host, user, key, remote dest dir, Test SSH, ▶ Run on Linux |
| 4 | **File Copy** | 3‑stage copy: configure → discover services → execute SCP/local copy |
| 5 | **AI Agent** | Optional LLM provider, test connection, setup guide, in‑app chatbot |

Click **▶ Run on Linux** (Tab 3) to execute the full pipeline.

---

## Configuration

All settings live in `appsettings.json`. Environment overrides use the `WITNESS_` prefix and a hierarchical `__` separator (e.g. `WITNESS_Jenkins__Url`). See [FEATURES.md § 10](FEATURES.md#10-configurable-settings) for the full schema.

Minimal example:

```json
{
  "Jenkins": {
    "Url": "https://jenkins.example.com",
    "User": "your-user",
    "ApiToken": "your-token",
    "Job": "FolderA/FolderB/job-name",
    "BuildTimeoutSeconds": 7200
  },
  "SysdevDir": "C:\\sysdev",
  "WitnessTitle": "Witness Run",
  "Linux": {
    "Host": "10.0.0.5",
    "User": "root",
    "KeyPath": "",
    "DestDir": "/root/witness_runs"
  },
  "Ai": { "Provider": "None" }
}
```

---

## Output

Each run produces:

```
sysdev/runs/<timestamp>/
├── jenkins/        artifacts/, console.log, console.jsonl, build_info.json, *_url.txt
├── scripts/        generated witness_*.sh
├── media/          *.mp4 screen recording(s)
├── security/       sha256sums.txt
├── witness.pptx    title slide + Build‑In‑Progress + Thank‑You + embedded video
└── manifest.json   run id, job, build number, result, duration, timestamps
```

---

## Documentation

- [FEATURES.md](FEATURES.md) — full feature matrix (UI, stages, AI, rollback, file reference)
- [Presentation/WitnessBuild_Architecture_Reference.md](Presentation/WitnessBuild_Architecture_Reference.md) — architecture diagrams and component reference
- [Presentation/WitnessBuild_FAQ.md](Presentation/WitnessBuild_FAQ.md) — frequently asked questions
- [Presentation/WitnessBuild_PPT_Script.md](Presentation/WitnessBuild_PPT_Script.md) — slide‑by‑slide deck content
- [Presentation/WitnessBuild_Audio_Script.md](Presentation/WitnessBuild_Audio_Script.md) — speaker notes
