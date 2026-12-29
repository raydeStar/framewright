# Run Framewright from source

Most people should [download the Windows build](https://github.com/raydeStar/framewright/releases/latest) instead. Use this page to work on Framewright, or to add local voice, music, or tablet access.

## With Codex

Open the cloned repository as a local Codex task and send:

> Use `$framewright-setup` to configure Framewright on this workstation. Inspect
> what is already installed before asking me questions. Explain every file,
> download, login, and provider capability before changing it. Do not start a
> generation job. When setup is ready, launch Framewright and open its Setup
> drawer for me.

Codex asks which runtime and generation lanes you want, inspects ComfyUI and its installed models read-only when requested, writes only ignored workstation configuration, and leaves unselected providers disabled. It never needs an API key pasted into chat. See [the transparent setup contract](CODEX_SETUP.md).

## By hand

### Prerequisites

- Windows 10 or 11 with PowerShell
- Docker Desktop (recommended), or .NET SDK `10.0.203` and Node.js `24` for native development
- FFmpeg and FFprobe, only when validating production video through the native runtime; Docker includes both
- ComfyUI, Codex, direct OpenAI, the Reference Asset Compiler, voice, and music are optional until you use the action that needs them

### Launch

```powershell
git clone https://github.com/raydeStar/framewright.git
cd framewright
.\scripts\start.ps1
```

The launcher opens [http://127.0.0.1:5179](http://127.0.0.1:5179). It prefers the managed Docker runtime and falls back to the native Windows path when Docker Desktop is unavailable. Codex ImageGen, local voice, and every ComfyUI submission lane start off. Turn on ComfyUI images, ComfyUI video, or one-click Codex images in **Settings**, under **Image and video generation**, which also tests the ComfyUI address. `scripts/setup.ps1` remains available for voice, music, and scripted setup.

```powershell
.\scripts\start.ps1 -Rebuild  # rebuild after container or application changes
.\scripts\start.ps1 -Native   # deliberately use the native development path
```

Both launch modes use the same ignored project data root and leave the external ComfyUI queue alone.

### Install a build on this computer

From a source checkout, `.\scripts\install-local.ps1 -PublishPath <extracted folder>` installs the same package under `%LOCALAPPDATA%\Framewright`. It adds Start Menu shortcuts (Framewright, Stop Framewright, and Framewright with local voice) and applies updates atomically, keeping your work.

## Docker

```powershell
.\scripts\docker.ps1 rebuild
.\scripts\docker.ps1 start
.\scripts\docker.ps1 status
.\scripts\docker.ps1 logs
.\scripts\docker.ps1 stop
```

The container packages Framewright, SQLite, FFmpeg, FFprobe, and the pinned Codex CLI. It binds only to `127.0.0.1:5179`, reaches an existing ComfyUI service through `host.docker.internal`, and never packages model weights or arbitrary external workflows.

To enable the optional direct OpenAI lane, place `OPENAI_API_KEY=...` in the ignored `.env`. The value is injected only into the service environment.

## Local voice

```powershell
.\scripts\setup-voice-worker.ps1
.\scripts\docker.ps1 start
```

Voice inference stays native on Windows so it can use the local GPU. Setup downloads the pinned model weights (about 9 GB) into `%LOCALAPPDATA%\FramewrightVoice`; weights, worker credentials, process state, and logs stay outside the repository and the replaceable application package. If the optional worker is absent, Framewright starts in a visibly degraded mode while board, image, review, and export work remain available.

## Music

Framewright stores editable compositions and immutable revisions. Use [Local instruments](goals/local-score.md) to write a lead sheet, render piano, cello and band parts on the CPU, compare level-matched takes and export MIDI and stems. The separate [YuE2 service](YUE2_MUSIC.md) can render an ABC-backed revision.

## Tablet access

Framewright is responsive and pen-friendly. For encrypted access on a trusted local network:

```powershell
.\scripts\create-tablet-certificate.ps1
.\scripts\start-tablet.ps1 -CertificatePath "$env:LOCALAPPDATA\Framewright\certificates\framewright-tablet.pfx"
```

The certificate includes hostname, localhost, and current IPv4 subject-alternative names. The explicit HTTP LAN escape hatch is not equivalent to encrypted transport. Paired-tablet review is a preview in `v0.1.0`.

## Verification

```powershell
.\scripts\verify.ps1
```

The release gate covers:
- the .NET build and integration contracts
- TypeScript, linting, formatting, the production bundle, and the dependency audit
- desktop Chromium and iPad-sized WebKit journeys, including accessibility checks
- backup/restore and launcher fallback
- Docker environment projection, container health, writable storage, and restart persistence
- voice-worker ownership

Browser tests use an isolated temporary database on port `5180`. They never reuse the artist-facing database or contact the configured ComfyUI service.

For packaging and rollback proofs:

```powershell
.\scripts\publish-local.ps1
.\scripts\smoke-package.ps1
.\scripts\smoke-installer.ps1
.\scripts\smoke-launcher.ps1
.\scripts\package-zip.ps1     # the portable zip, smoke-tested from its extracted copy
.\scripts\smoke-docker-persistence.ps1
```

Automated contracts do not masquerade as live-provider evidence. Before tagging a workstation release, record the actual GPU, workflow revisions, model locks, provider jobs, and output artifacts in [the release evidence matrix](RELEASE_EVIDENCE.md).

To prepare an exact, backed-up, provenance-stamped candidate from a clean and pushed `main`:

```powershell
.\scripts\prepare-release-candidate.ps1
```

The command does the following, and never submits or interrupts ComfyUI work:
- refuses to start while Framewright jobs are active
- verifies the backup and the release gate
- rebuilds only Framewright, and proves the served commit matches the image label and `HEAD`
- builds the portable zip
- writes redacted QA evidence under `artifacts/release/`

Complete [the manual QA runbook](QA_RUNBOOK.md) before tagging the candidate.
