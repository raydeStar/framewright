# What Framewright does, in detail

The [front page](../README.md) is the short version. This page lists each feature, what Framewright keeps track of between shots, and which services it can work with.

## Features

| Feature | What it gives you |
| --- | --- |
| **Shot-first storyboarding** | Start a shot from one sentence and a length in seconds. Camera, action, lens, and references are there when you want them. The shot board shows stage, runtime, review state, and the next decision for the whole sequence. |
| **Visual continuity** | Character identity, wardrobe, location, prop, and style references are immutable and labelled by what they control. World rules stay separate from shot framing, and every generation records which references were actually attached. |
| **Review and approval** | Every generation is an immutable version. Pin feedback to a spot on the frame, compare versions, and approve only what passes. A new version never silently replaces approved work, and an open note blocks approval until it is resolved. |
| **Director Mode** | Point at a frame or a scene object and describe what should change. A browser agent reads exactly what you are looking at and stages a proposal; you review it and apply it. Proposing never generates, saves, or approves anything. |
| **3D scenes and previs** | Generate a static prop from a reference image, rig a humanoid, block out a scene from a reference, replace stand-ins with library models, and animate with clips and pivot motion. |
| **Rig & Animate** | Pick a character, give it a skeleton, bend it through test poses to find weak spots, and make it move by dragging its hands, feet and hips. A knee or hip in the wrong place can be dragged to where it belongs, and what looks wrong can be noted at the moment it was seen. An assistant connected over MCP can pose, look at, measure and save motions in the same place, read those notes, and suggest where joints belong. |
| **Animated takes** | Render a scene still into ordinary shot review. Once it is approved, render an exact-frame animated take, or send approved frames to a first/last-frame video workflow. |
| **Sound editorial** | Separate Dialogue, Voice, Effects, and Music lanes with sequence assembly and an independent stereo WAV mix export, so picture and sound stay separately editable. Overlapping clips on a lane stack into rows. **Export film** renders the cut as one MP4 with the mix, fades, normalized loudness, and soft captions from the dialogue text. |
| **Review and ship to a game** | Approve or send back any library asset (image, model, video, audio) with a reason, leave notes pinned to a spot, a moment, or a model view, and ship approved work to a game project as an engine-neutral bundle of files and a JSON manifest. |
| **Local-first and recoverable** | SQLite plus content-addressed media, durable provider jobs that survive a restart, editable project export and import, and verified backups with an offline restore tool. |

## From sketch to animated take

1. **Plan the shot.** Describe what happens; add camera, action, and timing when you want them, and lock the project delivery format.
2. **Block the composition.** Draw loose shapes, or stage poseable people, props, doorways, and movement arrows in the tablet-friendly sketch lab. A sketch is optional.
3. **Attach visual canon.** Assign approved character, wardrobe, location, prop, and style references.
4. **Generate and iterate.** Run a fast ComfyUI draft or a precision image pass, pin feedback directly on the frame, compare versions, and approve what passes review.
5. **Stage it in 3D.** Build the scene from generated props and rigged characters, frame a shot camera, and render a still into the same review path.
6. **Animate and assemble.** Render the approved scene as an exact-frame take, or use approved images as first and last frames for video, then assemble picture and sound on the sequence timeline.

## Built for visual continuity

| Production concern          | What Framewright preserves                                                                                                                                         |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Shot intention**          | Description, action, camera direction, framing, lens guidance, and project delivery settings                                                                       |
| **Character consistency**   | Immutable identity references, separate wardrobe references, defining traits, and exact-image pins                                                                 |
| **World and art direction** | Project-wide visual language, canon, always-preserve rules, and anti-drift constraints                                                                             |
| **Visual consistency gate** | Codex compares the exact current image to the versioned shot contract; a visible conflict can fix the image, update only the shot, or stay explicitly unresolved |
| **Composition**             | Optional underlays, pressure-aware sketching, poseable blocking, semantic placements, and spatial feedback                                                        |
| **Revision history**        | Version-bound notes and markup, version comparison, approval gates, and frozen generation manifests                                                               |
| **3D scenes**               | Scene instances pinned to exact model revisions, stand-in replacement that keeps identity and placement, notes anchored on an object, and frozen scene snapshots   |
| **Motion continuity**       | Project-locked resolution, approved versions as endpoints, optional last frames, take lineage, and encoded-video validation                                        |
| **Sound editorial**         | Separate Dialogue, Voice, Effects, and Music lanes, plus an independent WAV mix export instead of baked-in sound, and a finished MP4 from **Export film**                  |
| **Operational recovery**    | Durable provider jobs, exact prompt ownership, restart recovery, verified backups, and atomic local installation                                                  |

## Image generation without reference roulette

Framewright treats references as production roles, not a pile of unnamed images.

- A **composition frame** controls crop and blocking.
- **Pinned references** receive an explicit subject, region, or purpose.
- A bounded ComfyUI image slot is reserved for **global style** when the selected workflow supports it.
- Character identity, wardrobe, locations, and props stay separately labelled.
- References beyond what a workflow can take as images stay in locked textual canon, rather than pretending every workflow has unlimited image conditioning.
- Every provider packet records what was selected, what was actually attached, and which constraints survived dispatch.

ComfyUI integration is deliberately model-agnostic at the product boundary. Framewright validates allowlisted API-format workflows and their declared capabilities; the artist-facing flow does not assume a particular checkpoint or expose a node graph.

## 3D scenes and previs

Framewright's 3D path turns reference images into a small, editable scene you can shoot:

- **Image to 3D prop.** Pick a reference, say roughly how big the object is, and generate. The model arrives in the library at real size and names the reference it came from.
- **Prepare for runtime.** Reduce triangles, drop faces nothing can see, compress textures, or resurface materials. The triangle budget defaults to Auto: the compiler decides what the model should cost from what it is and how big it is, and says so before anything runs. Each result is a new, reviewable revision, never an overwrite.
- **Rig a humanoid.** Rig a standing figure on the UE5 Manny skeleton, review how it bends in a five-pose suite, and accept it as the current revision.
- **Block out a scene.** Drop in stand-ins by hand: a posable person, boxes, cylinders, spheres, a floor, and walls. Put any library picture in the scene as an image card, for a backdrop or, with transparency, a cutout. Move, turn, and scale objects with handles in the view, or type exact values. A browser agent can also read a reference into a blockout plan, people in poses and cards showing any library picture included, which builds nothing until you approve it. Either way, replace any stand-in with an exact library revision without moving anything else.
- **Animate.** Bind compatible clips to rigged characters with their own trim, speed, and loop, and give rigid parts pivot motion.
- **Shoot it.** Look through the shot camera to frame the delivery picture, render a delivery-sized still into shot review, and once it is approved, render an exact-frame animated take encoded with FFmpeg.

Modelling, rigging, and texture work is done by the separate [Reference Asset Compiler](REFERENCE_ASSET_COMPILER.md), which runs locally with Blender. Framewright finds an installed Blender on its own (on PATH, in Program Files, in a Steam library, or the usual macOS and Linux places) unless you point it at one; see [Setting it up](REFERENCE_ASSET_COMPILER.md#setting-it-up). Framewright owns the library, revisions, scenes, review, and shot binding.

![A rigged character open for inspection, with its four revisions listed beside it](screenshots/framewright-model-rig.jpg)

*Every step makes a new revision that names where it came from.*

## Generation routes

| Route                | Best for                                                                  | Connection                                                                   |
| -------------------- | ------------------------------------------------------------------------- | ---------------------------------------------------------------------------- |
| **Fast Draft**       | Composition loops and reference-guided working frames                     | Your existing local ComfyUI service with a validated Framewright workflow    |
| **Codex ImageGen**   | High-fidelity generation or edits using the current shot packet           | Official Codex CLI and the workstation's ChatGPT/Codex login                 |
| **Direct GPT Image** | Optional direct OpenAI image generation and editing (preview)             | A separate OpenAI Platform project API key                                   |
| **Video**            | Text- or image-to-video with an approved start frame and optional last frame, generated or set up as a camera move (push in, truck, crane) across one image | Allowlisted external ComfyUI video workflow (H3)                          |
| **3D models**        | Props from reference images, runtime preparation, and humanoid rigging    | Local [Reference Asset Compiler](REFERENCE_ASSET_COMPILER.md) and Blender |
| **Local voice**      | Character voice auditions and approved voice profiles                     | Optional authenticated native Windows worker                                 |
| **Music**            | Editable compositions rendered to audio, kept separate from picture (preview) | [Local CPU instruments](goals/local-score.md) or [YuE2](YUE2_MUSIC.md) |

Every route starts switched off. Provider credentials never persist in browser storage. Codex authentication and OpenAI API authentication are deliberately separate: a ChatGPT/Codex login is not an API bearer token, and the direct OpenAI lane needs its own project key.

## Project delivery settings

Project delivery is explicit and consistent: dimensions, aspect ratio, frame rate, color space, and audio sample rate belong to the project. Named formats (Widescreen HD or 4K, Cinema scope, Vertical) fill those values without preventing deliberate custom settings.

## Trust boundaries

Framewright targets one trusted artist workstation; it is not a hosted multi-tenant service. The web service listens only on loopback unless you explicitly enable [paired tablet access](RUNNING_FROM_SOURCE.md#tablet-access).

- The React client is an untrusted presentation layer. ASP.NET Core owns validation, approvals, persistence, credentials, and job state.
- Generation is explicit. Framewright never clears, interrupts, reorders, cancels, or harvests another ComfyUI prompt.
- The provider's request ID is persisted before polling, so restart recovery resumes the exact job rather than silently posting a duplicate.
- Workflow selection is allowlisted server-side. The browser cannot submit arbitrary node graphs or filesystem paths.
- OpenAI API keys use a Windows CurrentUser DPAPI envelope or service-environment injection. They are excluded from browser state, SQLite, logs, child Codex processes, backups, and exports.
- Director Mode's browser (WebMCP) tools read the exact context on screen and stage proposals. Applying a proposal is always the artist's action, and no tool approves canon or starts a provider job.
- The loopback MCP server exposes curated read-only tools and one approval-marked candidate import, not raw database, provider, queue, or filesystem control.

See [Framewright architecture and trust boundaries](ARCHITECTURE.md) for the full system contract.
