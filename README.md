<h1 align="center">Framewright</h1>

<p align="center">
  <strong>Plan a film shot by shot, on your own PC.</strong><br>
  Sketch it, block it in 3D, generate it, review it, and cut it together, all in one place.
</p>

<p align="center">
  <a href="https://github.com/raydeStar/framewright/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/raydeStar/framewright?label=release&color=6fb7d3"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-3c7d4f"></a>
</p>

<p align="center">
  <a href="https://github.com/raydeStar/framewright/releases/latest"><strong>Download for Windows</strong></a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#what-you-can-do">What you can do</a> ·
  <a href="#what-you-need">What you need</a> ·
  <a href="#guides">Guides</a> ·
  <a href="#questions">Questions</a>
</p>

<p align="center">
  <img width="880" alt="One shot in three steps: a stick-figure sketch becomes an approved picture, plain 3D figures set the camera and the action, and the finished video follows them" src="docs/media/sketch-to-take.webp">
</p>

<p align="center"><em>One shot, start to finish: a stick-figure sketch, a rough 3D version, and the final take that follows it.</em></p>

Framewright is storyboarding and pre-production software for directors, writers, and small teams. You describe a shot, and Framewright keeps everything about it together: the characters, the camera, the references, every version, and what you approved.

It isn't a prompt box, and you never have to touch a node graph. Your projects stay on your computer, and every feature that sends work to an AI service is off until you turn it on.

## What you can do

<table>
  <tr>
    <td width="50%">
      <img alt="The shot board, with each shot's picture, status, and length" src="docs/screenshots/framewright-shot-board.jpg">
      <br><strong>See the whole sequence.</strong> Every shot, how far along it is, and what it needs next.
    </td>
    <td width="50%">
      <img alt="The sketch page, with two posed figures, an arrow between them, and the picture options beside them" src="docs/screenshots/framewright-sketch-to-image.jpg">
      <br><strong>Start from a scribble.</strong> Rough shapes set the composition. Your characters, camera, and rules go along with them.
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img alt="A shot with its versions down the left side and two numbered notes pinned to the picture" src="docs/screenshots/framewright-shot.jpg">
      <br><strong>Keep every version.</strong> Compare takes, pin notes to a spot on the picture, and approve the one that works. Nothing approved is ever overwritten.
    </td>
    <td width="50%">
      <img alt="Director Mode, with one picture filling the screen and its versions along the bottom" src="docs/screenshots/framewright-director-mode.jpg">
      <br><strong>Point and ask.</strong> In Director Mode, an AI agent sees what you're looking at and suggests a change. You decide whether to apply it.
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img alt="A 3D scene with two stand-in figures, a platform, and two pillars" src="docs/screenshots/framewright-3d-scene.jpg">
      <br><strong>Block it in 3D.</strong> Turn pictures into props, rig a character, place the camera, and render a still or a moving take.
    </td>
    <td width="50%">
      <img alt="The sequence page, with the shots in order and dialogue, effects, and music clips below them" src="docs/screenshots/framewright-sequence.jpg">
      <br><strong>Cut it together.</strong> Play the shots in order, with dialogue, voices, effects, and music on their own tracks. <strong>Export film</strong> turns the cut into one MP4.
    </td>
  </tr>
</table>

Pictures, models, references, music, and takes all live in one searchable library, so you can use them again. The [full feature list](docs/FEATURES.md) covers the rest.

## What it can look like

<p align="center">
  <img width="880" alt="A sword and spear fight in a treasure vault, with plain grey 3D on the left and the finished painted film on the right, moving together" src="docs/media/vault-before-after.webp">
</p>

These moments are from a 72-second fight scene made on one Windows PC. The movement was staged in Blender, and the opening pictures were painted with Codex. Then MiniMax H3 rendered every shot through Framewright, following the grey 3D frame by frame.

> That last step used a development version. Following a video you made elsewhere isn't available yet. Following a scene you blocked out in Framewright, as in the clip at the top, already works on `main`, which is newer than the release.

## Quick start

1. **Download** `framewright-<version>-win-x64.zip` from the [latest release](https://github.com/raydeStar/framewright/releases/latest) and extract it anywhere.
2. **Open** `Framewright Studio.exe` in the extracted `Framewright` folder. The studio opens in your browser at [http://127.0.0.1:5179](http://127.0.0.1:5179), which only your computer can reach. The app isn't code-signed yet, so Windows may ask you to confirm the first time: choose **More info**, then **Run anyway**.
3. **Look around** the sample project, or start your own from the project menu. You don't need to connect anything to plan, sketch, and review.

To stop, double-click **Stop Framewright.cmd**. Your work is in the `App_Data` folder beside it. To update, stop the studio and extract the newer zip over the same folder.

## What you need

Start with nothing but Windows, and add the rest when you want it.

| To do this | You need |
| --- | --- |
| Plan, sketch, review, arrange 3D scenes | Windows 10 or 11 |
| Export video | FFmpeg and FFprobe on your `PATH` |
| Generate pictures | [ComfyUI](docs/COMFYUI_SETUP.md) and about 49 GB of model files, or Codex with your ChatGPT login |
| Generate video | [ComfyUI with MiniMax H3](docs/COMFYUI_SETUP.md), about 39 GB of model files |
| Make and rig 3D models | [Reference Asset Compiler](docs/REFERENCE_ASSET_COMPILER.md) and Blender |
| Add voices or music | [Optional local tools](docs/RUNNING_FROM_SOURCE.md#local-voice) |

Making pictures or video on your own machine takes a capable GPU. Framewright doesn't include any AI models, and some have their own terms. **MiniMax H3's standard license leaves out some places, including the United States, the United Kingdom, and the European Union. [Read about it](docs/COMFYUI_SETUP.md) before you download the files.**

## Where things stand

[Version 0.1.0](https://github.com/raydeStar/framewright/releases/tag/v0.1.0) is the first release, for one person on a Windows PC they trust. Direct OpenAI pictures, YuE2 music, and tablet review are previews. This page also describes newer work on `main`, listed as **Unreleased** in the [changelog](CHANGELOG.md).

The app, its installer, and its backups are tested automatically. Live ComfyUI, H3 video, and local voice runs weren't recorded for 0.1.0. The [release evidence](docs/RELEASE_EVIDENCE.md) says exactly what was and wasn't checked.

## How it works

```mermaid
flowchart LR
    You[You, on a desktop or tablet] --> App[Framewright in your browser]
    Agent[AI agent, optional] -. suggestions .-> App
    App --> Service[Framewright service on your PC]
    Service --> Files[(Your projects and media)]
    Service --> Jobs[Job list]
    Jobs --> ComfyUI
    Jobs --> Codex[Codex or OpenAI]
    Jobs --> Compiler[Reference Asset Compiler]
    Jobs --> Audio[Voice and music tools]
```

- **You approve everything.** An agent can suggest a change. It can't approve work or start a generation.
- **Your ComfyUI queue is safe.** Framewright only tracks jobs it sent, and never clears, reorders, or cancels anyone else's.
- **A restart doesn't lose work.** Jobs are saved, so Framewright picks up the same one instead of sending it twice.
- **Keys stay private.** They're kept out of the browser, logs, backups, and exports.

It's built with .NET 10, React 19, and SQLite. [Architecture](docs/ARCHITECTURE.md) has the full picture.

## Guides

| If you want to… | Read |
| --- | --- |
| See every feature | [Features in detail](docs/FEATURES.md) |
| Generate pictures and video | [Set up ComfyUI](docs/COMFYUI_SETUP.md) · [Workflow templates](workflows/README.md) |
| Make 3D models | [Reference Asset Compiler](docs/REFERENCE_ASSET_COMPILER.md) · [3D conventions](docs/3D_CONVENTIONS.md) |
| Organize pictures, models, and sound | [Asset library](docs/ASSET_LIBRARY.md) |
| Send approved work to a game | [Shipping to a game](docs/GAME_BUNDLE.md) |
| Run it from source, or use a tablet | [Running from source](docs/RUNNING_FROM_SOURCE.md) · [Setup with Codex](docs/CODEX_SETUP.md) |
| Understand or change the code | [Contributing](CONTRIBUTING.md) · [Architecture](docs/ARCHITECTURE.md) · [Implementation handoff](docs/IMPLEMENTATION_HANDOFF.md) |
| Check a release | [Changelog](CHANGELOG.md) · [Release evidence](docs/RELEASE_EVIDENCE.md) · [Manual QA](docs/QA_RUNBOOK.md) |
| Report a security problem | [Security](SECURITY.md) |

## Questions

**Is it free?** Yes, it's open source under the MIT License. Services you choose to connect, such as Codex or OpenAI, have their own terms and costs.

**Do I need a GPU?** Not to plan, sketch, review, or arrange scenes. You do for local pictures, video, 3D models, and voices. Codex makes pictures in the cloud instead.

**Does it replace ComfyUI?** No. ComfyUI does the generating. Framewright looks after the shots, references, versions, and approvals around it.

**Will my characters stay consistent?** Framewright sends the exact references you approved and records what each one was for. How closely the result follows them still depends on the model you use.

**Do I have to use an AI agent?** No. Everything an agent can help with also works by hand.

**Does it run on macOS or Linux?** Not yet. Version 0.1.0 supports Windows only.

**What's in this repository?** The app, its tests, its guides, and small workflow templates. It has no model files, credentials, or private projects. The screenshots show the sample project that comes with the app. The clip at the top is from a made-up test project, and the vault fight is a short excerpt from a finished film.

## License

Framewright is released under the [MIT License](LICENSE). That covers the app, not the AI models you connect to it. Work it builds on is credited in [third-party notices](THIRD_PARTY_NOTICES.md).

<p align="center">
  <strong>Build every shot with intention.</strong><br>
  Made by Mark Hall, <a href="https://github.com/raydeStar">from Emberworks</a>.
</p>
