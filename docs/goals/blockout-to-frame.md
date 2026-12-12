# Goal: From blockout to finished frame

**Project:** Framewright
**Created:** 2026-12-10
**Branch:** `feat/blockout-to-frame`, from `main` at `7ab2317`.
**Overall status:** IN_PROGRESS. The artist accepted this plan and D1-D4 on 2026-12-10.
**Active milestone:** none in engineering. B10 (Max for follow-motion takes) is `VERIFIED`: the artist approved LAB-015's Max video on 2026-12-11. Then the artist's front-end QA (section 6). B09's verdict is positive for the route without audio (2026-12-11); it stays `CONTRACT_VERIFIED` until the audio run, which waits on D5. B06 is `CONTRACT_VERIFIED` and waits on download consent for its LoRA, its live canary, and the artist's judgement. B05 is `CONTRACT_VERIFIED` and waits on install consent for its model, its live canary, and the artist's judgement. B08 is `CONTRACT_VERIFIED` and waits on its live canary and the artist's judgement. B07 is `VERIFIED`. B03 is `CONTRACT_VERIFIED` and waits on the artist's live canaries and judgement. B04 is `CONTRACT_VERIFIED` and waits on an actual-host check.

> Deliver small, working increments. Prove each increment's agreed contract
> before dependent work advances. Defer breadth and polish, not correctness that
> the next increment requires.

This is an implementation goal, not a claim that these capabilities exist. It
was drafted from a source reading of this checkout at `5999c0a` (branch
`feat/viewer-lookdev-close-inspection`) and of `github.com/storytold/artcraft`
at its 2026-12-10 head. No workstation, provider, or running application was
exercised to write it.

Kickoff instruction:

```text
Execute docs/goals/blockout-to-frame.md from its current evidence ledger.
Follow the applicable AGENTS.md. Establish the current baseline first.
Work through one dependency-ready milestone at a time. Implement, test,
inspect the actual result, repair failures, and record evidence before advancing.
Do not weaken acceptance criteria, invent passing evidence, or rebuild existing
features. Ask before any download, install, provider call, or GPU job.
```

Status vocabulary and evidence labels follow
[the Director Mode goal](director-mode-3d-scenes.md#status-and-evidence-vocabulary):
`NOT_STARTED`, `IN_PROGRESS`, `CONTRACT_VERIFIED`, `VERIFIED`, `BLOCKED`;
**D** deterministic, **A** actual application with real persistence, **H**
actual agent host, **L** authorized live provider, **V** recorded human visual
acceptance, **P** packaged runtime.

## 1. Outcome

An artist blocks a shot in 3D with stand-ins, says which stand-in is which
character, and gets a finished frame that keeps the blocking: the same
positions, poses, facing, scale, and camera, with each stand-in replaced by its
approved character, wardrobe, and the project's look. Later milestones add
clean cutouts for image cards and a re-shoot of an approved frame from a new
camera angle.

The finished frame is an ordinary unratified draft. It goes through the
existing review, notes, ratification, final, and video gates unchanged.

### What exists, and the gap

| Piece | State today | Evidence |
| --- | --- | --- |
| 2D sketch blocking with cast | Shipped. A Sketch person blocker carries `IdentityMode` (Unique person, Exact character, Anonymous), `CharacterReferenceId`, and `WardrobeReferenceId`. Generation turns blockers into a positioned `BLOCKING OBJECT CONTRACT` and tells the model the composition is "a rough blocking guide, not artwork to preserve". | `blockingKitModel.ts`, `BlockingKit.tsx`, `StudioRepository.BuildBlockingContract`, `GenerationOrchestrator.cs` |
| 3D staging | Shipped by the Scene setup kit (K01-K05): stand-ins, handles, look through the shot camera, a person stand-in with nine poses named as in Sketch, and image cards. | [scene-setup-kit.md](scene-setup-kit.md) |
| 3D still to shot | Shipped. **Render still for review** imports the still as the shot's new current **Draft candidate** and records a `SceneShotBinding` with a frozen scene, camera, and timing snapshot. | `SceneShotService.RenderStillAsync` |
| Gap | A 3D person stand-in has no cast. The only way forward from a scene still is **Regenerate from feedback**, which tells the model the image is "the current generated frame" and to preserve identity and wardrobe. For a still full of grey stand-ins, that is the wrong instruction. | `GenerationOrchestrator.cs` current-frame branch |

### Origin of the ideas

The artist reviewed ArtCraft on 2026-10-08 (the Scene setup kit) and again on
2026-12-10. This goal takes up the ArtCraft ideas that kit deferred or did not
cover:

| ArtCraft feature | Milestone |
| --- | --- |
| Character identity transfer: a posed mannequin guides the final character | B01-B04 |
| Background removal for cutouts | B05 |
| Angles: re-shoot an image from a new camera orbit (`PageAngles`, Qwen-Image-Edit-2511 angles route) | B06 |
| Joint-level character posing | B07 |
| Record the scene's timeline and send it to a video model as a reference video (ArtCraft uses Seedance 2.0) | B09, on H3's own reference-to-video node |

B08 is not from ArtCraft. It pins H3's first and last frames with two
finished blockout frames, the fix that already held light and camera steady
on hand-made shots.

**Licence.** ArtCraft was relicensed to MIT OR Apache-2.0 on 2026-10-10
(commit `8abde751`, PR #2043). Its code may now be reused with attribution.
The exceptions are the ArtCraft name and logos and the files its `NOTICE`
lists as third-party (game sound effects, memes, skyboxes, MMD motion data,
Mixamo renders). Never copy those. Any ported code keeps its copyright line, and
the port adds the MIT notice to a new `THIRD_PARTY_NOTICES.md` in the same
commit. Prefer Framewright's own contracts over ported code. ArtCraft's
generation runs through its hosted service, so none of its provider, credit,
or routing code applies here.

## 2. Boundaries

- Manual controls come first. Every milestone has an ordinary UI path; agent
  conveniences come after and are never required.
- Reuse the 2D cast vocabulary, validation, and blocking contract wording. One
  meaning of "Exact character" across Sketch and Scene, not two.
- Explicit **Generate** remains the provider boundary. Staging, casting,
  previewing a contract, or an agent proposal never dispatches anything.
- A finished frame never replaces the scene still, the binding, or any
  ratified revision. It is a new unratified candidate citing its sources.
- No downloads, custom-node installs, provider calls, or GPU jobs without the
  artist's agreement immediately before. B01-B04 need no new model; B05 and B06
  do and are gated.
- Live canaries run one model family at a time, with the voice and YuE2 workers
  stopped first. Stacked model loads have crashed this workstation before.
- Real-app evidence for ComfyUI routes uses the stand-in ComfyUI on a spare port
  with an isolated data root, never the artist's ComfyUI.
- Schema changes need an isolated old-schema migration check with a
  pre-migration backup, a restart, and a working-package round trip.

### Non-goals

- Gaussian splat worlds and "image to location". ArtCraft uses World Labs'
  hosted, paid Marble. Revisit when a local route exists.
- Middle keyframes for H3. Its conditioning carries keyframes at frame
  positions, but the stock node exposes only first and last, and the model's
  tasks are named text, first-last, and reference. Untested; revisit only with
  evidence.
- A layered, masked 2D canvas. Pins, markup, and region notes cover current
  needs; a mask canvas is a separate product decision.
- ArtCraft's model aggregator, credits, or hosted API.

## 3. Decisions

D1-D4 were accepted by the artist as recommended on 2026-12-10. D5 is open
until B09.

| ID | Question | Decision |
| --- | --- | --- |
| D1 | Should **Render still for review** keep making the still the shot's current draft? | Keep it. It is verified behaviour, and the video path reads the binding's still. Add an explicit **Render from blockout** action instead. |
| D2 | Where does a stand-in's cast live: the scene instance or the shot binding? | The scene instance. A set is staged once and shot many times with the same people in it. The binding's frozen snapshot already captures the cast at still time. |
| D3 | Is an image card a stand-in to replace or a plate to keep? | A per-card choice, stored with the card and stated in the blocking contract. It defaults to **Keep as background plate**; the artist switches a card to **Replace** when, for example, a cutout stands in for a person. |
| D4 | Which engines can render from a blockout? | The same three as Regenerate from feedback: the ComfyUI Qwen-Image-Edit sketch route, GPT Image edit, and Codex ImageGen. On 2026-10-30 the Qwen sketch route drifted toward flat anime, while GPT Image with the style reference attached held the painterly look. So no engine is hard-wired; capability preflight picks, and the artist chooses. |
| D5 | May a shot's voice clip be a conditioning input for picture generation, so H3 moves the mouth to the real line? | Recommended: yes, for the B09 canary only. H3's own generated audio is discarded, and picture and sound stay separate deliverables. Revisit before any route ships it. Open until the artist answers before B09's audio run. |

## 4. Milestones

| ID | Observable increment | Depends on | Evidence |
| --- | --- | --- | --- |
| B00 | Baseline recorded; Scene setup kit licence note corrected | none | D |
| B01 | Cast the stand-ins: a person is a unique person, an exact character, or anonymous, with an appearance/role reference; a card is kept or replaced | B00 | D, A, migration, package, desktop + tablet |
| B02 | The service derives a blocking contract from a scene still, and the artist can read it before generating | B01 | D, A |
| B03 | **Render from blockout** turns a scene still into a finished draft | B02 | D, A, L, V |
| B04 | An agent's blockout plan can propose the cast | B01, K06 (`CONTRACT_VERIFIED`, so B04 is deterministic development until a host check) | D, A (shim), H |
| B05 | **Cut out** makes a transparent revision of a picture for a card | B00 | D, A, L, V |
| B06 | **New angle** re-shoots an approved frame from a new camera orbit | B00 | D, A, L, V |
| B07 | Joint-level posing of the 3D person stand-in | B01 | D, A, migration, package, desktop + tablet |
| B08 | **Video from two blockout frames**: matched start and end drafts pin H3's first and last frames | B03 | D, A, L, V |
| B09 | **Follow blockout motion** canary: the animated blockout as an H3 reference video | B08, M17 | D, A, L, V |
| B10 | **Max for follow-motion takes**: a reviewed follow take promotes to Max on its own engine | B09 verdict | D, A, L, V |

B05 and B06 are independent of B01-B04 and can run in either order.

### B00. Baseline

**Deliver:** Record the frontend check, the scene and scene-setup journeys, and
the backend suite on the new branch. Confirm the licence wording corrected with
this draft is present in `scene-setup-kit.md` and
`docs/IMPLEMENTATION_HANDOFF.md`.

### B01. Cast the stand-ins

**Deliver:** The scene inspector shows the Sketch blocker's cast controls for
a selected person stand-in: identity mode, character reference (Exact
character only), and appearance/role reference. The object list and the
placement note show who a person is cast as (the view draws no object labels).
A selected card gets the D3 choice: Keep as background
plate, or Replace. One migration (the next free schema version; v27 is the
latest on this checkout) adds nullable columns on `SceneInstances` for the
four values. Validation is shared with the Sketch blocker's rules, not copied:

- Exact character requires a character reference.
- References must exist in the active project.
- Cast fields on anything but a person are refused, and the card choice on
  anything but a card.

**Prove:**
- A cast person and a Replace card survive save, reload, restart, and a
  working-package import. An import keeps each authority's id, so the cast
  must come back unchanged and still name authorities the new project holds.
- An uncast person, a card left on the default, and every other stand-in
  serialise without the new fields. Their frozen snapshots must be
  byte-identical to before, as K04 required.
- Each refusal leaves the scene version unchanged: an exact character with no
  reference, another project's reference, an unknown id, cast fields on a
  box, and a card choice on a person.
- Old-schema migration with a pre-migration backup.
- Journeys on desktop Chromium and iPad-sized WebKit.

### B02. A blocking contract from the scene

**Deliver:** The scene service derives the blocking objects from a
`SceneShotBinding`'s frozen snapshot, never from the browser. Each stand-in
visible through the frozen shot camera gets:

- framed centre and size in frame percent;
- pose;
- facing, snapped to the Sketch values (Front, Three-quarter left or right,
  Profile left or right, Back) from its yaw relative to the camera;
- full-body, meaning the whole figure is inside the frame;
- cast.

Stand-ins outside the frame are left out. Partly visible ones are marked.
Cards carry their D3 choice. The text reuses the `BLOCKING OBJECT CONTRACT`
builder, with its wording adjusted for 3D stand-ins rather than stick
figures. The shot inspector shows the derived contract read-only under "What
the generator will be told".

*Scope adjustment (2026-12-10, during B02):* the stand-ins are plain coloured
mannequins and blocks, not grey, so the wording says not to keep their
colours. How many reference images the selected engine will receive, and which
go as text only, moves to B03: the engine is chosen there, and B02 has no
engine to count for.

**Prove:**
- Projection fixtures: a figure dead centre, one at each frame edge, one
  behind the camera, one partly cropped, and one turned through each facing
  sector.
- The server's projection agrees with the browser's `sceneFraming.ts` on a
  shared fixture within a stated tolerance. Two implementations of one
  geometry must not drift.
- The same snapshot always yields byte-identical contract text.
- Deriving the contract creates no job, manifest, or candidate.

### B03. Render from blockout

**Deliver:** On a shot whose current candidate came from a scene still, a
**Render from blockout** action, with the D4 engine choice, freezes a
manifest. The manifest holds:

- **Composition:** the binding's still asset and hash.
- **Lineage:** the binding id and snapshot hash.
- **Blocking contract:** the B02 contract.
- **Authorities:** every cast character and appearance reference at its exact
  version, ordered cast-first and labelled to match the contract.
- **Context:** world rules, the shot's authorities, and its constraints.

The prompt says the composition is a 3D blocking guide whose stand-ins are
placeholders, never artwork to keep. A completed job adds an unratified Draft
candidate. The still, the binding, and every earlier candidate stay as
history; none is edited.

The source is a scene binding of this shot that the artist picks, defaulting
to the latest. It is read from its frozen snapshot, so later scene edits never
leak into an older still. The request
carries the shot version the artist saw, and a mismatch is refused like any
other stale edit. Later drafts made from the same binding do not make it
stale, so the artist can try another engine on the same blockout. If the
scene has been saved since the still, the action says the still is older than
the scene and offers **Render still for review** first. It never mixes the new
scene with the old still.

Identical frozen inputs resolve to the existing manifest, as everywhere else.
When an engine is unavailable, it shows as unavailable with the reason. Beside
the engine choice, "What the generator will be told" shows how many reference
images that engine will receive and which go as text only (moved here from
B02). The
manual path through Sketch and Regenerate from feedback keeps working.

**Prove:**
- **D:** manifest contents, attachment order, and prompt labels for each
  engine. The reference-capacity overflow is reported, not silently dropped.
  A stale shot version is refused and creates nothing. A scene saved after
  the still is reported. A second engine on the same binding makes a second
  manifest. Identical inputs are deduplicated. Duplicate provider delivery
  imports once.
- **A:** with the stand-in ComfyUI and a fake GPT Image endpoint, on desktop
  and tablet: stage two cast people, render the still, render from blockout,
  and see a new draft beside the untouched scene still. Reopen it after a
  restart.
- **L:** one canary per engine the artist authorises, one model family at a
  time.
- **V:** the artist judges whether position, pose, facing, scale, and framing
  held, and whether the cast and the painterly look are right compared with
  the style reference. **V** is required for `VERIFIED`. Without it, the
  milestone stays `CONTRACT_VERIFIED` and says what the artist still has to
  look at.

### B04. Agents can propose the cast

**Deliver:** `propose_scene_blockout` person items accept the B01 cast fields,
validated by the same service rule. The plan review names the cast, and Build
copies it. The director context lists each stand-in's cast. No tool can start
Render from blockout.

**Prove:**
- Shim-agent journey: stage, review, build, save, reopen. The planned cast
  equals the hand-placed cast.
- Refusals leave no plan or item behind.
- The WebMCP registration test pins the widened schema.
- `H` stays open until an actual host is exercised, so `CONTRACT_VERIFIED`
  until then.

### B05. Cut out a picture

**Deliver:** A **Cut out** action on an image revision runs a gated matting
route and imports a transparent PNG as a new revision with lineage: source
revision, its hash, the route, and the model. The source is never replaced. A
card can cite the cutout. The route is off by default and preflights through
`/object_info`; when it isn't installed it shows as unavailable, and importing
a PNG that already has transparency keeps working.

Before asking to install anything, name the model weights, the ComfyUI node
pack, their exact versions or hashes, and their licences. BiRefNet (MIT) is the
first candidate. Avoid non-commercial weights such as RMBG-2.0 (CC BY-NC 4.0).

**Prove:**
- **D:** workflow library validation, lineage, and refusal of non-image
  inputs.
- **A:** the stand-in ComfyUI returns a transparent PNG, and K05's pixel
  sampling shows the card's clear region unfilled.
- **L:** one authorised canary.
- **V:** the artist judges the edges on hair and fine detail.

### B06. New angle from an approved frame

**Deliver:** A **New angle** action on any image revision with a real image
asset:

- An orbit control: rotate in 45-degree steps, tilt (low, level, high, top),
  and zoom (wide, medium, close), shown on a small sphere around the subject.
- A target shot the artist picks, either the same shot or another, such as the
  reverse.
- Explicit Generate.

The route is Qwen-Image-Edit-2511 plus a multiple-angles LoRA, the same pairing
ArtCraft calls through fal. Before asking to download it, confirm the exact
repository, file hash, licence, and prompt format. The manifest freezes the
source asset and hash, the angle values, and the target shot's authorities.
The output is an unratified Draft candidate on the target shot.

**Prove:**
- **D:** angle values are bounded and snapped, the manifest is frozen, the
  workflow validates, and a stale target shot is refused.
- **A:** the stand-in ComfyUI on desktop and tablet.
- **L:** one authorised canary.
- **V:** the artist judges whether identity and the painterly look survive the
  turn.

### B07. Joint-level 3D posing

**Deliver:** Select a joint on a person stand-in and turn it with a handle. A
custom pose stores per-joint turns in a nullable column, and a named preset
stays a name. The B02 contract describes a custom pose in words, from the
nearest preset plus the changed limbs. ArtCraft's FK helpers
(`frontend/libs/components/pagescene/src/lib/engine/KinHelpers`) work on the
bones of skinned rigs (`THREE.Bone`, `SkeletonHelper`), not on a primitive
mannequin, so write the stand-in feature fresh. Posing a rigged library
character's bones is where those helpers fit. That is a candidate follow-on,
ported with attribution, not part of B07.

**Prove:**
- Joint edits survive save, reload, restart, migration, and a package round
  trip.
- A handle grab never orbits the camera.
- Journeys on desktop and tablet. Physical stylus checks are recorded
  separately.

### B08. Video from two blockout frames

H3's image-to-video node re-injects its first and last frames at every
sampling step and never repaints them (ComfyUI `comfy_extras/nodes_minimax_h3.py`,
`MiniMaxH3ImageToVideo`). Pinning both ends is what held light and camera
steady on hand-made shots. Here both ends come from one set, one light, and a
geometrically exact camera. H3 still decides how people move between the two
frames.

**Deliver:**
- **Two ends, one set.** The artist renders a blockout still at the shot's
  start and one at its end. The existing still-time control already allows
  any time inside the shot range. For a camera move, the end still may use a
  different shot-camera framing, and each still keeps its own binding and
  camera.
- **End to match the start.** On the end binding, **Render end to match**
  works like B03 with one addition: the artist picks a finished start draft,
  and that draft is attached as the first visual reference. It is labelled as
  the continuity anchor: match its identities, wardrobe, light, and look, and
  change only what the blockout moved. Run sequentially; never render both
  ends blind in parallel.
- **Video from the pair.** Prepare video offers **Use blockout pair**. It
  pre-fills First Frame and Last Frame with the two drafts, and pre-fills a
  motion brief derived from the two frozen snapshots: which stand-ins moved,
  from where to where in frame, and how the camera changed. The brief is
  plain, editable text. Nothing is saved until the artist prepares the video,
  and the existing endpoint-compatibility confirmation still applies.
- **No new provider route.** B03's engines make the stills and the existing H3
  image-to-video route makes the clip.

**Prove:**
- **D:** motion-brief fixtures: a figure that crosses frame, a camera truck, a
  push-in, and nothing moving, which must say so. The end manifest cites the
  start draft first, by asset and hash. A start draft from another shot is
  refused. Pre-filling writes nothing.
- **A:** with the stand-in ComfyUI on desktop and tablet: start still and
  draft, end still and matching draft, prepare the video from the pair, a
  stand-in clip imports, and everything is still there after a restart.
- **L:** one authorised canary on a real blockout pair. Run the image phase,
  restart ComfyUI, then run H3, so only one model family is loaded at a time.
- **V:** the artist judges whether the motion reads, whether the two ends
  match, and whether light and look hold across the shot.

### B09. Follow blockout motion (canary)

ComfyUI also ships **MiniMax H3 Reference to Video**
(`MiniMaxH3ReferenceToVideo`, same file), which Framewright does not use yet.
It takes:
- up to 9 reference pictures;
- up to 3 reference videos of 2-15 s at 24 fps, trimmed to H3's 17k+5 frame
  grid;
- each reference video's soundtrack, and up to 3 standalone audio clips.

The prompt names them `<Picture i>`, `<Video k>`, and `<Audio j>`. They are
presented in a fixed order: pictures, then videos, each with its soundtrack's
`<Audio j>` label just before its `<Video k>`, then standalone audio. The node
has no keyframe inputs, so it cannot pin an exact first frame, and it needs
H3's audio VAE as an input. Nobody knows yet whether H3 follows a reference
video's motion closely or treats it as a loose hint. B09 finds out before
anything is built around it.

**Deliver:**
- **The route.** A workflow `h3-video-reference.json` and its
  `workflows/library.json` entry. The route is off by default, and its
  preflight through `/object_info` covers the node and the audio VAE file.
- **The option.** Prepare video shows **Follow blockout motion** only when the
  route is enabled. Its inputs:
  - `<Video 1>`: the shot's animated blockout take (the M17 render of the
    bound scene range), re-encoded to 24 fps when the project rate differs, and
    refused outside 2-15 s;
  - `<Picture 1>`: the finished start draft;
  - `<Picture 2>` onward: the cast's character and appearance references;
  - optional `<Audio 1>`: the shot's voice clip, only after the artist answers
    D5.
- **Freezing.** The manifest freezes every input by asset and hash, in tag
  order. The prompt is built with the same tags, for example: "Follow the
  camera move and blocking of `<Video 1>`; the figure on the left is
  `<Picture 2>`". Output imports like any H3 take, video only; H3's own audio
  is discarded.
- **Canary report.** Run one short shot three ways:
  - B08's two-frame take, as the baseline;
  - the reference route without audio;
  - the reference route with the voice line.

  Record each run's settings, timings, and the artist's verdict on motion
  adherence, look, identity, and lip sync.

**Prove:**
- **D:** the tag order matches the node's fixed presentation order. A take
  outside 2-15 s or at the wrong rate is refused or explicitly resampled,
  never silently. The manifest is frozen. The route shows as unavailable when
  disabled or when the audio VAE is missing.
- **A:** the stand-in ComfyUI accepts the reference prompt, including the
  tags, and returns a clip that imports.
- **L:** the canary runs, each authorised immediately before, one model family
  at a time.
- **V:** the artist's verdict.

**Finding (2026-12-10), corrected by the first live run.** An earlier
reading held that the node's `audio_vae` input was optional, so the shipped
workflow loaded no audio VAE. The installed node declares it required, and
it encodes with it only for reference audio. ComfyUI refused the first live
prompt ("Required input is missing (audio_vae)"), and nothing was queued. The
workflow now loads `minimax_h3_audio_vae_fp32.safetensors` for that input, and
the take stays silent. The connection test and the dispatch preflight now also
compare each node's required inputs with `/object_info`, so a mismatch shows
before anything is sent. An audio run still waits for D5.

**Finding (2026-12-10), second and third live runs.** Twice the take stalled
at H3's text encoder, the step that reads the prompt, the pictures and the
reference video. The first time, H3 was still loaded from the two-frame take.
The second time, ComfyUI had been freshly started and only the video VAE was
still loaded. Both times the GPU was full, 1.4 to 1.6 GB spilled into shared
memory, and nothing moved for over ten minutes. The cause is the reference's
size. The take is already 24 fps, so it was sent unconverted at 3840 × 1608,
and H3 reads a reference that large at 1568 × 656: about 2.5 times the Low
canvas, in both its video VAE and the text encoder. The workflow now scales
the take to the generation's own canvas (`ImageScale`, area, centre crop)
before H3 reads it.

A negative verdict is a valid result. Record it, leave the route off, and
close B09. Only a positive verdict justifies a follow-on milestone to make the
route an ordinary choice.

**Verdict (2026-12-11): positive, for the route without audio.** Asked "Is
your verdict on the follow-motion route positive, so that I build Max support
for follow-motion takes and then run LAB-015's v11 as a Max pass?", the
artist answered "Yes, build Max". B10 follows. The run with the voice line
still waits on D5.

### B10. Max for follow-motion takes

Until now a follow-motion take could not be promoted: B09 refused it as a
canary. The artist's positive verdict lifts that one refusal. Nothing else
about the route changes.

**Deliver:**
- **Promote.** **Promote {quality} take to Max** on a follow take asks the
  follow-motion engine, and the server prepares the Max packet from the
  reviewed one: the frozen `followBlockout` section (take, pictures, prompt)
  copied unchanged, the same seed, the Max steps and canvas.
- **The same checks as any promotion,** with two differences that follow from
  how the take was made:
  - the shot's saved endpoints are not compared, because a follow take never
    used them: its start frame is its own frozen `<Picture 1>`, checked by
    hash at dispatch, and the take, not an end frame, decides where it lands;
  - the packet froze the cast its figures name, which the shot need not
    list, with the shot's own references, in one list. Promotion derives the
    cast again from the take's frozen scene still, and the frozen list must
    still be exactly that cast and the shot's references now, each at the
    version frozen. A reference the shot gained or dropped since the review
    refuses the take, as for any take.
- **Delivery.** The Max file is checked against the project's delivery format
  and converted to tagged Rec.709 like any Max take.

**Non-goals:** the switch stays off by default and labelled experimental; no
audio run (D5); no change to what a follow take sends or how it is reviewed.

**Prove:**
- **D:** the ordinary H3 engine is refused for a follow take, and so is the
  follow engine while it is switched off, with nothing sent. On its own engine
  the Max packet keeps `followBlockout` byte for byte, and ComfyUI gets 32
  steps, the Max canvas, the delivery size, the same prompt and seed, and the
  same take bytes. The untagged output is converted once. A changed cast
  version, or a reference the shot gained or dropped since, refuses the take,
  and so does a follow take promoted without its cast read again; an ordinary
  take whose saved endpoints moved is still refused.
- **A:** the Promote button sends the follow engine for a follow take and the
  ordinary engine for any other (desktop Chromium and iPad WebKit).
- **L:** one authorised Max render of a reviewed follow take.
- **V:** the artist's approval of the Max video, made by the artist in the app.

## 5. Progress and evidence ledger

| ID | Status | Notes |
| --- | --- | --- |
| B00 | VERIFIED | Branch `feat/blockout-to-frame` from `main` `7ab2317`, before any B01 change. Frontend `check`: typecheck, lint, format and 90/90 unit tests pass. Backend: 443/443. Journeys: `e2e/scenes.spec.ts` and `e2e/scene-setup.spec.ts`, 40/40 on desktop Chromium and iPad-sized WebKit. The working tree also held unrelated uncommitted edits to the Codex image adapter, Codex runtime, model generation service, and the web `package.json` (line endings only); they are not part of this goal and were never staged. The licence wording is present in `scene-setup-kit.md` and `docs/IMPLEMENTATION_HANDOFF.md`. |
| B01 | VERIFIED | Schema: migration `20261210-stand-in-cast-v28` adds nullable `SceneInstances.PlaceholderIdentityMode`, `PlaceholderCharacterReferenceId`, `PlaceholderWardrobeReferenceId`, and `PlaceholderCardRole`. `BlockingCast.Validate` is now the one identity rule for Sketch blockers and scene stand-ins. Only non-default values are stored, and switching away from Exact character drops the character. D: `SceneStandInCastTests` (a cast person, an anonymous person, an uncast person, a Replace card, a Plate card, and a box survive a restart and a working-package import; the uncast person, the plate card, and the box describe with exactly their pre-cast JSON keys; ten refusals each leave the scene at its version: exact character with no character, unknown identity mode, unknown character id, another project's character, unknown appearance id, an over-long id, cast on a box, an appearance on a card, a card role on a person, an unknown card role), `SchemaMigrationTests.StandInCastV28UpgradesAWorkstationWhoseStandInsCannotBeCast` (old-schema upgrade with a pre-migration backup; existing people and cards come back uncast and kept), `unit/sceneCast.test.ts` (7). Package prerequisite: the import silently dropped every authority (export key `authorities`, import key `references`), so a cast could not survive a package. Fixed in `5d60a6d` with `PortableProjectTests.AWorkingPackageCarriesTheProjectsAuthoritiesWithTheirHistoryAndPictures`, which failed on the old import. Sabotage, each caught then restored: skipping the project check on cast authorities (refusal test), keeping a character on a non-exact figure in the service (round-trip test) and in the browser (unit test), and a migration that forgets one column (migration test). A: `e2e/scene-setup.spec.ts` cast journey on desktop Chromium and iPad-sized WebKit casts an exact character with an appearance, sees the service refuse an exact character with no character (version unchanged), makes a second figure anonymous, marks a card Replace, saves, reloads to the same controls, then uncasts the figure and keeps its costume. Screenshots `scene-cast.png` and `scene-cast-controls.png`. Backend 447/447. Frontend `check` passes with 97/97 unit tests. `e2e/scenes.spec.ts` plus `e2e/scene-setup.spec.ts`: 42/42 on desktop and tablet. The unrelated uncommitted edits noted in B00 were still in the working tree. Agent read context does not report the cast yet; that is B04. |
| B02 | VERIFIED | `GET /api/scene-stills/{bindingId}/blocking` (`SceneBlockingService`) derives the contract from the binding's frozen snapshot only, and `GET /api/shots/{shotId}/scene-stills` lists a shot's stills, newest first. Geometry: `SceneFraming` mirrors the viewport: the orbit camera (now one function, `orbitCameraPosition` in `sceneFraming.ts`, which the viewport uses), three.js's XYZ turns, near-plane cutting, and each pose's measured bounds. Shared fixture `fixtures/scene-blocking/projection.json`: nine pose extents and seven cases of eight corners (a centred figure, a turned seated figure, a box over the left edge, a box turned on three axes and stretched, an angled card, a box straddling the camera, a box behind it). Stated tolerance: 1e-5, scaled by the value, because six-decimal rounding grows for corners near the lens. `unit/sceneBlocking.test.ts` holds the fixture to three.js and `buildMannequin`; `SceneBlockingTests` holds the service to the fixture. D: a figure across each of the four frame edges is cut by that edge only; ten turns cover all six facing sectors; a figure tipped face up or down has no facing; a wall running past the lens reaches the frame edge; an object beside the frame is left out; the text states crops, motion, and a prone figure's head, and never invents a missing character. The API journey (two cast people, a Replace card, a Plate card, a library model, a crate behind the camera, a floor) returns byte-identical JSON twice, after a later scene edit, and after a restart; reading creates no job, manifest, candidate, or binding; an unknown id and another project's still are not found. `SketchBlockingContractTests` pinned Sketch's contract text before its identity and clothing words moved into `BlockingCast`, and passes after. Sabotage, each caught then restored: Euler order reversed; facing left and right swapped; the part behind the lens not marked; the near-plane cut skipped (missed at first, so `AWallRunningPastTheLensReachesTheFrameEdge` was added, which then caught it); Sketch's clothing words changed; another project's still readable; a plate card treated as replaced; in the browser, the orbit camera's yaw term changed. A: `e2e/blockout-to-frame.spec.ts` on desktop Chromium and iPad-sized WebKit stages two cast people and a crate, renders a still in the Scene workspace, and finds **What the generator will be told** in the shot inspector with the service's exact words. It moves the hero and renders again; the panel follows the newer still and the older still keeps its words. After a reload, no job, manifest, or candidate has appeared. Screenshots `blockout-contract-screen.png`, `blockout-contract-objects.png`, and `blockout-contract-words.png`; on a tablet the panel scrolls into the inspector drawer. Backend 468/468. Frontend `check` passes with 101/101 unit tests. `e2e/scenes.spec.ts`, `e2e/scene-setup.spec.ts`, and `e2e/blockout-to-frame.spec.ts`: 44/44 on desktop and tablet. The scope adjustment is recorded under B02 above. Limits: an object with a clip or motion is described at its saved placement, not where the still shows it at the still time, and the text says to follow the composition where they differ. Authority names are read when the contract is read; B03 freezes them into the manifest. A library model is framed by its stored profile, so a deleted model is left out. Agents cannot read the contract yet. The unrelated uncommitted edits noted in B00 were still in the working tree. |
| B03 | CONTRACT_VERIFIED | `POST /api/scene-stills/{bindingId}/render-from-blockout` (`SceneBlockoutRenderService`) prepares a Draft manifest through the ordinary repository path, given a `SceneBlockoutSource`. The manifest takes the still as its composition, never a current-frame edit, with no sketch. It puts the B02 contract in the brief once. The still's cast comes first in source order (each framed person's character, then what it wears), then the shot's references. Comment pins are not carried. A `sceneBlockout` object freezes the binding, snapshot hash, scene and version, still, cast, and engine. Every other manifest serialises as before. The engine is in the hash, so a second engine on the same still is a second manifest, and identical inputs give back the first. Preflight blocks and dispatch refuses any engine but the frozen one. `SceneBlockoutWording` tells GPT Image, Codex, and ComfyUI that image 1 is a 3D blocking guide whose stand-ins are placeholders, and it replaces the sketch's "rough blocking guide" line. `GET /api/scene-stills/{bindingId}/render-plan` reports each engine's readiness and capacity, which references go as images and which as text (the planner and workflow choice preflight uses), and the scene's current version. D: `RenderFromBlockoutTests` (real API, fake GPT Image handler, fake Codex runtime) covers: plan order and capacity (ComfyUI fast draft 2 slots and turned off, GPT Image 8); a stale shot version (409), local proof (400), and an unknown still (404), none of which creates work; manifest contents (still, PrecisionDraft, cast-first authorities with their source order, the contract once, the world rules and the shot's constraints, lineage, no current-frame edit, sketch, scene objects, or placements); deduplication; a Codex manifest that is a second manifest; the wrong engine blocked and refused; a GPT Image dispatch whose labels and files share one order (blocking guide, style, Pilot, Navigator, Flight jacket, Harbour), which adds one Working Draft and leaves earlier candidates and the binding unchanged; a duplicate delivery that adds nothing; a Codex packet prepared before that draft refused as stale (409), with a fresh one getting the Codex labels; a scene saved after the still reported; a restart; and another project's still not found. `GenerationAdapterContractTests.ComfyUIRenderFromBlockoutTellsTheModelImageOneIsAStandInGuide` covers three uploads, the blockout base rule, IMAGE 2 style, IMAGE 3 Pilot, and Navigator and the jacket as text with the slots reason. `unit/sceneBlocking.test.ts` covers what each engine would receive, the still's age, the default engine, and what became of an identical render (a failed or cancelled one points at Retry in the jobs list). Sabotage, each caught then restored: twelve in the service (a blockout treated as a current-frame edit; the engine left out of the lineage; the cast after the shot's references; dispatch to another engine allowed; the composition called a rough sketch; GPT Image, Codex, or ComfyUI not told image 1 is a blocking guide; the blockout flag not passed to the engines; a newer scene not reported; a stale shot version ignored; ComfyUI's workflow capacity ignored by the plan) and four in the browser (the chosen engine ignored, an image-bound reference listed as text, an older still not reported, a failed identical render described as running). A: the real app, built from this tree, ran on loopback port 5190 with an isolated data root, a stand-in ComfyUI on 8199, and a stand-in GPT Image endpoint on 8198. The fake key was set in that process only, and Codex was absent. On desktop Chromium and iPad-sized WebKit, the journey stages two cast people and a crate, renders the still in the Scene workspace, then renders from blockout with GPT Image and with ComfyUI fast draft from the shot inspector. Each draft arrives as a new working version beside the untouched still. GPT Image received four files in order (still, Pilot, Navigator, Flight jacket), image 1 labelled `3D BLOCKING GUIDE`. ComfyUI received the blockout base rule, IMAGE 2 Pilot, IMAGE 3 Navigator, and the jacket as text ("all 2 visual reference slots are already assigned"). After a restart every draft and still came back, and each render plan still answered. The committed journey `e2e/blockout-to-frame.spec.ts` (desktop and tablet) shows what each engine would receive, why none can start on the test server, and the older still's notice with **Open the scene to render a new still**. Its layout check that nothing runs past the inspector's edge caught a 12px overflow, now fixed. Screenshots: `blockout-render-engines.png` and `blockout-render-older-still.png`. The stand-in harness and its screenshots are local scratch, not tracked. Backend 470/470. Frontend `check` passes with 105/105 unit tests. `e2e/blockout-to-frame.spec.ts`: 4/4 on desktop and tablet. Scope notes: the action shows on any shot with a scene still, not only one whose current candidate came from it, so newer drafts never hide a shot's stills. The older-still notice opens that scene, where **Render still for review** is, instead of rendering a still from the inspector. "Cast-first" is source order. The planner still binds style first, then characters, then clothing, so cast never displaces the style image. L: NOT RECORDED. No live engine was called; one canary per engine the artist authorises, one model family at a time. The artist deferred the canaries on 2026-12-10 while the GPU was in use. V: NOT RECORDED. The artist still has to judge whether position, pose, facing, scale, and framing held, and whether the cast and the painterly look match the style reference. Codex dispatch is contract-tested with a fake runtime only. No tool can start a render from blockout. The unrelated uncommitted edits noted in B00 were still in the working tree. Clean-clone gate at `e0ae6d0` (2026-12-10): `npm audit --audit-level=high` fails on cross-spawn 7.0.6, which only eslint brings in, with the same lock file as `main`. With only the audit skipped, every other step passed except 16 browser journeys. 14 of them also fail on `main` (`7ab2317`): film export, the sound lane, inline candidate review, director mode, the archived-preview context, the model import and model revision journeys, and the tablet model review. The other two, desktop model review and tablet model import, passed on `main` alone; neither touches code this branch changes. Front-end QA (2026-12-10) found the render and older-still buttons never took their layout: `.primary.compact` and `.secondary.compact` outranked them, so the labels stayed on one line at 36 px. The edge check above could not see a label spilling over its own padding. Fixed in the QA commit, and the journey now checks label width and touch height. **Live (L), 2026-12-10.** The server ran `2fcc614`, plus the artist's own uncommitted Codex adapter changes in the working tree. The run was in the artist's app on 5179, in a new project made for it (SH-010, scene v4: two cast figures, a hauler, a quay). Codex ImageGen made the start draft from the approved 0 s still in 287 s (job `19f0e957`, 1938 × 811). It then made the end, matched to that draft, from the 4 s still in 304 s (job `ee567db0`). Both kept the cast, the place, and the painterly look, and the start followed the blocking closely. The end put Ennix where the still shows him. Remora, though, kept her saved facing instead of turning: the contract described an object turning on a pivot at its saved placement, not at the still's time. B08 records the fix. V is owed. |
| B04 | CONTRACT_VERIFIED | `propose_scene_blockout` person items take `identityMode`, `characterReferenceId`, and `wardrobeReferenceId`. `SceneBlockoutService` checks them with `SceneService.ValidatePlaceholder` (the scene save's rule), checks the named authorities against the active project as a save does, and stores them through `SceneService.CastColumns`. A cast on a box, a card, a library match, or a shapeless item is refused, not dropped. Migration `20261210-blockout-plan-cast-v29` adds three nullable columns to `SceneBlockoutItems`. Build copies the cast. A plan whose cast authority has left the project builds nothing. The plan review names each planned person's cast in the object list's words. `get_director_context` gives each object a `cast` (identity, character and appearance by id and name, or a card's role) and `castAuthorities` (the project's Character, Wardrobe, and Role authorities, up to 40). `contextVersion` stays 1. D: `SceneBlockoutCastTests` covers three cases. (1) A plan casts an exact character in a jacket, an anonymous figure in the same jacket, an anonymous figure sent a character (dropped, as a save drops it), an uncast person, a card, and a box; review shows each cast; staging creates no scene, instance, or job. After Build and a restart the built stand-ins match the same cast placed by hand byte for byte; the director context names each cast and offers only Character, Wardrobe, and Role authorities; a working package carries the built and the planned cast with the authorities they name. (2) Ten refusals behind a valid cast person stage no plan and no item: exact character with no character, an unknown identity mode, an over-long id, an invented character, another project's character, an invented appearance, a cast box, a dressed card, a cast library match, and a shapeless cast. (3) A plan whose character was removed underneath it builds nothing and stays Pending, still naming the character. `SchemaMigrationTests.BlockoutPlanCastV29UpgradesAWorkstationWhosePlansCannotCast`: old-schema upgrade with a pre-migration backup; the earlier plan comes back uncast and still builds; a new plan casts at once. Sabotage, each caught by a failing test and restored byte for byte: the plan drops the cast it was sent; a cast with no shape is silently dropped; another project's character is accepted; Build forgets the cast; Build ignores a cast authority that has left; the review omits the planned cast; the director context leaves out the cast; the context offers every authority, not only Character, Wardrobe, and Role; the migration forgets a column. In the browser, each caught by a named journey and restored: the plan review leaves out the cast (`blockout-to-frame.spec.ts`), and the tool schema renames `identityMode` (`webmcp.spec.ts`). A first attempt at both broke the build instead and was not counted. A (shim): `e2e/blockout-to-frame.spec.ts` on desktop Chromium and iPad-sized WebKit. The agent reads the director context, which offers the project's characters. Two casts nobody could place are refused and stage nothing. The agent stages a cast plan, and the review names the cast before anything is built. The artist builds it, places the same pilot by hand with the ordinary cast controls, saves, and reloads. The planned and hand-placed placeholders are identical, and the reread context names the cast. Screenshots `blockout-plan-cast.png` and `blockout-plan-cast-built.png`. `e2e/webmcp.spec.ts` pins the tool list, so no tool renders from blockout, and pins the widened item schema. Counts at the B04 working tree: backend 474/474; `npm run check` 105/105 unit tests with typecheck, lint, and format; `blockout-to-frame`, `scene-setup`, `scenes`, and `webmcp` journeys 62 passed on desktop and tablet. The one failure, `webmcp.spec.ts` "director context follows an archived preview rather than the live head", also fails on `main`. No server MCP tool exists for blockout plans, so only the browser schema widened. H: NOT RECORDED. No actual host was exercised; the journeys use the WebMCP shim, which proves the contract, not host support. The unrelated uncommitted edits noted in B00 were still in the working tree. Clean-clone gate at `7507ba2` (2026-12-10), with only `npm audit` skipped as at B03: `npm run check` 105/105, backend 474/474, and every other step passed except 15 browser journeys, each one of the 16 recorded at `e0ae6d0`; desktop model revision passed that time. |
| B05 | CONTRACT_VERIFIED | **Cut out** in the image inspector (`CutOutPicture.tsx`) asks `GET /api/assets/{assetId}/cutout-readiness` first (`Ready`, `Off`, `NeedsSetup`, `Missing` with each file and its `models/` folder, `Unknown`, `NotAPicture`; reading only `/object_info`), then queues one job on an explicit click: `POST /api/assets/{assetId}/cutout`, studio header required. `ImageCutoutService` refuses a non-picture (400), an unknown id (404), anything not ready (409), and a second click while one is waiting, creating nothing. `ComfyUiCutoutAdapter` (`comfyui-cutout`, purpose `Cutout`, so no draft, final, or video picker lists it and the general image route refuses it) binds the picture into `workflows/cutout.json` (core ComfyUI nodes `LoadBackgroundRemovalModel`, `RemoveBackground`, `InvertMask`, `JoinImageWithAlpha`; `birefnet.safetensors`), persists the prompt id before polling, and refuses a result that is not a PNG, has no alpha, or is not the picture's size. The job freezes the picture by hash as composition and parent, and the result becomes the current revision of the same stack with the lineage "Cut out of v{n} ({hash}): background removed by ComfyUI with birefnet.safetensors"; the source stays, unchanged. The panel follows its job, reloads the open stack on success, and says why on failure. Production setup has its own switch (`ComfyUiCutoutEnabled`: off by default, kept when a caller leaves it out, locked by an environment setting); the connection test lists the route once on. The image stage draws a checkerboard behind pictures, and the scene's image card list labels a stack's revisions `· v{n}` and `· current`. **D:** strict Release build 0 warnings; ImageCutout, GenerationSetup, WorkflowLibrary, ComfyUiLiveFeedback, and GenerationAdapterContract tests 70/70; full backend suite 499/499; frontend `check` exit 0 (112 unit tests). Server sabotage 20/20 caught; browser sabotage in a scratch clone 10/10 caught, each by a failing assertion; every file restored byte for byte. **A:** `e2e/cutout.spec.ts` 8/8 (4 journeys, desktop Chromium and iPad WebKit). Real application on isolated data against a scratch stand-in ComfyUI (a fake on a loopback port that keeps only the red crate, stamped STAND-IN): turned on in Production setup, cut out, the stack showed v2 current over the checkerboard with v1 kept and the lineage, an image card in a scene stood only the crate, and after a restart the reopened stack still held both; desktop and tablet 2/2, restart and reopen 1/1, rerun 2/2. Not done: installing `birefnet.safetensors` (consent needed, with its hash checked), the live canary (L), and the artist's look at the edges (V). |
| B06 | CONTRACT_VERIFIED | **New angle** in the image inspector (`NewAnglePicture.tsx`): an orbit of eight 45-degree stops (a radio group with arrow keys that move choice and focus together, plus Turn left/right), tilt (low, level, high, top), and zoom (wide, medium, close), read back in the LoRA's words; a target shot the artist picks, with the picture's own shot preselected and marked; nothing sent before **Generate new angle on {shot}**. `POST /api/shots/{shotId}/new-angle` (`NewAngleService`) prepares a frozen packet and sends nothing: rotate snaps to 45 within one turn, and beyond a turn, an unknown tilt or zoom, a non-picture, or an unknown picture is 400, an unknown shot 404, a changed shot 409, creating nothing. Purpose `NewAngle` is declared only by `comfyui-new-angle`, so no draft, final, or video picker lists it and the general prepare route refuses it. The manifest freezes the picture as the only composition (asset and hash), the target's intent and authorities without its review pins, and `newAngle` (source asset and hash, rotate, tilt, zoom, view, the sentence `<sks> {azimuth} {elevation} {distance}`, and the LoRA file). Generate runs the existing preflight (read-only `/object_info`, naming a missing LoRA and its `models/loras` folder) and dispatch, which refuses a packet whose shot moved on. The adapter binds the picture and sentence into `workflows/new-angle.json` (Qwen-Image-Edit 2511 with `LoraLoaderModelOnly` at 0.9, seed from the manifest hash), persists the prompt id before polling, and after a restart mid-job reconnects to that prompt without sending anything twice. The result is an unratified draft that becomes the target shot's current frame; the source picture is untouched. Production setup has its own switch (off by default, kept when a caller leaves it out, locked by an environment setting); the connection test lists the route once on. The panel says queued, then which shot holds the draft, and leaves the toast to the studio's job dock. **D:** strict Release solution build 0 warnings; NewAngle, GenerationSetup, and WorkflowLibrary tests 33/33; full backend suite 516/516; frontend `check` exit 0 (117 unit tests). Server sabotage 26/26 caught; browser sabotage in a scratch clone 17/17 caught (unit, desktop journey, and iPad layout defects), each by a failing assertion; the first run missed one, two heights sharing the LoRA's words, which a new unit test now pins; every file restored byte for byte. **A:** `e2e/new-angle.spec.ts` 6/6 (desktop Chromium and iPad WebKit), including a check that each tilt and zoom radio keeps a tappable size beside its word. Real application on isolated data against a scratch stand-in ComfyUI (a fake on a loopback port that mirrors and tints the picture and stamps STAND-IN with the sentence it was sent): turned on in Production setup, set back view, elevated, close-up, picked SH-020, generated; the stand-in received `<sks> back view elevated shot close-up` and the LoRA in node 13, and SH-020 showed the draft as its current frame while the picture kept one revision; desktop and tablet 2/2, restart and reopen 1/1, and the picture's own shot preselected in the real app. Found and fixed on the way: the arrow keys left focus behind, the iPad radios had no size, and the panel's toast raced the studio's. Not done: downloading the LoRA (consent needed, hash to check), the live canary (L), and the artist's judgement of identity and look (V). |
| B07 | VERIFIED | Schema: migration `20261210-stand-in-joint-pose-v30` adds nullable `SceneInstances.PlaceholderJointsJson`, with a pre-migration backup. A preset stays a name. A custom pose stores an XYZ turn in radians at all eleven joints, each within ±π and rounded to a ten-thousandth, beside the preset it started from; turns equal to the preset's own store nothing. `PersonPose` owns the joints, the preset turns, the checks, and the stored form. Joints on a non-person, a missing or unknown joint, or a bad angle are refused and leave the scene as it was. The B02 contract measures a custom pose from the figure's parts as three.js does (`PersonPose.Extents`), and tells it as the nearest preset plus the limbs that moved more than 0.1 rad, e.g. "a custom pose close to pointing, with the left arm moved". The whole body's lean counts ten times a limb in choosing the nearest preset. The blocking panel and `get_director_context` (`selectedObject.placeholder.customPose`) say the same. In the Scene workspace, **Pose** joins Move, Rotate, and Scale for a selected person. A limb click chooses its joint, and the rotate handle turns that joint. The inspector's **Pose joints** group does the same from the keyboard or touch: a joint picker, X/Y/Z turns in degrees, and **Reset**. Choosing a preset replaces a custom pose. D: `StandInJointPoseTests` (3): a custom pose survives a restart and a working package while a preset stays a bare name; every joint refusal leaves the scene as it was; a still of a custom pose is measured as drawn and told as its nearest preset and the moved limbs, in the contract and the director context. `SceneBlockingTests.TheServicePosesMeasuresAndTellsEveryFixtureFigureAsTheViewportDoes` holds `PersonPose` to the fixture's `poseTurns` and eight `customPoses`, which `unit/sceneBlocking.test.ts` holds to three.js and the drawn figure. `unit/scenePoses.test.ts` covers joint order, preset turns, rounding, wrapping, and the words. `SchemaMigrationTests.StandInJointsV30UpgradesAWorkstationWhosePeopleCannotHoldACustomPose`: old-schema upgrade with a pre-migration backup; existing people come back as presets and can then hold a custom pose. Sabotage, each restored byte for byte. Service, 15 caught: a custom pose not stored; a reopened figure forgets its pose; a preset's own turns kept as numbers; turns stored unrounded; a box keeps joints; a missing joint accepted; an out-of-range turn accepted; the contract tells a custom pose as its preset; the contract names the starting preset rather than the nearest; framing measures the preset, not the pose; an arm's words forget its elbow; the bounds leave out a hand; a flipped sign in the turn matrix's Y term; the director context omits the custom pose; the migration forgets the column. The first run missed the flipped sign, because no fixture figure twisted a joint about its upright axis; the fixture gained a waist twist with both arms out, and it is caught. A first attempt at the director-context case broke the build and was not counted. Unit, 4 caught: the whole body counted as one limb, turns kept unrounded, an arm's words forget its elbow, a custom pose re-centred on itself. Browser (desktop pose journey), 7 caught: the handle's turn lands on the wrong joint; a handle press also orbits; a limb click chooses no joint; a changed pose is not redrawn; a reopened figure is drawn at its preset; choosing a preset keeps the joint turns; a stand-in is rebuilt on every edit. The first run missed "a changed pose is not redrawn". That found a defect present since September (`bafff8a`). The server reports a stand-in as available while the viewport marks it as a placeholder, so the viewport's reuse test never matched a stand-in, and every edit rebuilt every stand-in, mid-drag included. The in-place re-pose was never reached. The fix (`21f7a37`) reuses an unchanged stand-in, keyed by shape, size, pose, picture, and name (its colour), and the journey now tilts the whole figure and checks that the ring stays under the pointer mid-drag (planted rebuild: 16 px; allowed: 2) and moves once the figure settles onto the floor. A: `e2e/blockout-to-frame.spec.ts` "a person stand-in is posed joint by joint…" on desktop Chromium and iPad-sized WebKit: Pose, a limb click, a handle drag of the left shoulder, a keyboard bend of the right elbow, placement unchanged, save (camera unchanged, so no orbit), reload with the same fields and the same drawn limbs within 2 px, a scene still whose contract and panel name the custom pose, Reset, the hip tilt, and a preset that saves as a bare name. Screenshot `posed-figure.png`. The first tablet run failed: a swing of the left arm overhead was told as "close to prone". That was a wording defect, not a tablet one; it is fixed by weighting the whole body, with a unit case and the fixture case "pointing with the left arm overhead, still standing". Package: the working package carries `SceneInstanceRecord` rows whole, so the column rides along; the first `StandInJointPoseTests` case proves the round trip. At the B07 working tree, after the reuse fix: `blockout-to-frame`, `scene-setup`, `scenes`, and `webmcp` journeys 64 passed on desktop and tablet; the two failures were the archived-preview context journey, which also fails on `main`. Backend 479/479 (Release). Clean-clone gate at `21f7a37` (2026-12-10), with only `npm audit` skipped as at B03 (cross-spawn via eslint, the same lock file as `main`): `npm run check` 111/111 unit tests with typecheck, lint, and format; bundle build; release audit; Release `--warnaserror` rebuild; backend 479/479; script and Python tests (one GPU smoke test skipped); no vulnerable NuGet packages; journeys 210 passed, 6 skipped, 16 failed. The 16 are the ones recorded at `e0ae6d0`, and none touches a scene or a stand-in. Desktop model revision, which passed at `7507ba2`, timed out at the same step as at `e0ae6d0`. Physical stylus: NOT RECORDED. The rigged library character's bones (ArtCraft's FK helpers) remain a candidate follow-on. The unrelated uncommitted edits noted in B00 were still in the working tree. |
| B08 | CONTRACT_VERIFIED | **Render end to match:** on an end still, the blocking panel offers **Start draft to match**, listing blockout drafts of the same shot rendered from another still of the same scene, newest first. With one chosen, the render plan and the manifest cite that draft first, ahead of the look and the cast, as a frozen continuity anchor (`sceneBlockout.continuityAnchor`: candidate, version, start binding, and the picture's asset and hash). Every engine labels it `CONTINUITY ANCHOR` (the start frame of this shot: match faces, hair, build, clothing, place, light, colour, and rendering; change only what the blocking guide moved), and the brief adds an end-frame continuity contract once. Dispatch resolves the anchor by hash, and preflight lists it first and blocks a changed picture. Refused, with nothing created: an unknown draft, another shot's draft, a still's own candidate (not a blockout render), a draft from the same still, and a draft from another scene. The button reads **Render end to match with {engine}**, and each still keeps its own choice. **Use blockout pair:** `GET /api/shots/{shotId}/blockout-pairs` lists each end with its start, newest first, with a motion brief that `SceneBlockoutMotion` writes from the two stills' frozen contracts and cameras: who crosses the frame and between which thirds, who comes closer or moves away, a pose change, a turn, who leaves or enters the frame, and the camera's truck, boom, push-in, pull-back, pan, tilt, arc, crane, or zoom; a held shot says nothing moves. Generate video shows the pair and **Use blockout pair** fills Start frame, End frame, and the brief, unticks the endpoint check, and saves nothing; preparing works as before. No new provider route. D: `BlockoutPairTests` (7): the end-to-match journey through the service (plan, refusals, frozen anchor, preflight, GPT and Codex request order, the pair and its brief, the video prepare from the pair, a tampered picture blocked, the pairs unchanged after a restart), and brief fixtures for a figure crossing, a camera truck, a push-in, a held shot, each camera move, and subjects leaving and entering. `GenerationAdapterContractTests.ComfyUIEndToMatchBindsTheStartFrameToTheFirstReferenceSocket`. A unit test for the pair helpers. Journey (desktop and tablet): the picker, the plan asked again with the start, the thumbnail, the label, the request body, the choice kept per still; the pair fills the dialog without a write, and preparing gives a Video packet with both ends and the brief. Sabotage, each restored byte for byte. Service, 25 caught: the start frame not bound first; dispatch leaving it out; it not frozen; the brief without continuity; a changed start picture passing preflight; preflight leaving it out; the same still, another shot's draft, and a still's own candidate accepted; the plan offering the still's own drafts; the plan not listing the start frame; a pair reading one still twice; a still subject said to move; a truck read the wrong way; matching frames not a held shot; a push-in, a pan, a zoom, a pose change, and a turn missed; a subject leaving or entering not named; ComfyUI, GPT Image, or Codex given no continuity words. Browser and unit, 12 caught: a current start not left as the current frame; a pair's versions the wrong way round; the render forgetting the start draft; the plan not asked again with it; the action keeping its plain name; a choice following the artist to another still; the start picture not shown; Use blockout pair leaving the brief, leaving the end frame, ticking the endpoint check, or saving the ends; a shot with no pair offering one. A (stand-in ComfyUI and GPT Image, isolated data, desktop Chromium and iPad-sized WebKit): a start still and a GPT Image draft; the pilot moved across and turned; an end still; **Render end to match** with GPT Image and with ComfyUI, each engine receiving the start draft first as `IMAGE 2: Start frame (Continuity)`; the pairs and the brief read through the service; **Use blockout pair** in Generate video, then Review Low settings and Generate Low pass through the H3 route; the stand-in clip (an ffmpeg cross-fade from the start to the end draft, stamped STAND-IN) imports as the shot's Video version, with the take frozen on both drafts and the brief, and plays. After a restart, every draft, pair, brief, and clip is still there and the clip plays. Backend 492/492; frontend `check` (typecheck, lint, format, unit tests) passes; `e2e/blockout-to-frame.spec.ts` 10/10 on desktop and tablet. Not done: L, one authorised canary on a real blockout pair (images, then restart ComfyUI, then H3); V, the artist's judgement of the motion, the two ends, and the light. **Live (L), 2026-12-10, same server.** The pair above (draft v7 to v8) went through **Use blockout pair** and a Low H3 take in 148 s (job `d9a94a83`, 992 × 416, 96 frames). Ennix walks from the right third to the centre, the camera holds, the light stays steady, and both ends hold. The suggested brief was wrong: it said "Nothing moves between the two frames". Both stills come from one saved scene, and the brief compared saved placements. The run used the artist's path instead, a brief edited by hand. The fix: `SceneBlockingService.AtTime` places an object turning on a pivot where the still's time has it, holding the end pose as the viewport does. The contract now says "this is where it is at 3 s", the panel says "placed where it is at …", and `SceneBlockoutMotion.At` compares the two stills the same way. `AStillPlacesAFigureTurningOnAPivotWhereItIsAtTheStillsTime` and `AFigureTurningOnAPivotWithinOneSavedSceneIsSaidToMove` both fail without it. The fix has not yet run live. V is owed: the artist's look at the clip. |
| B09 | CONTRACT_VERIFIED | **Follow the animated blockout take (experimental)** in Generate video, shown only once Production setup's **Follow blockout motion with ComfyUI H3 (experimental)** switch is on (off by default, kept when a caller leaves it out, locked by an environment setting). Ticked, it reads `GET /api/shots/{shotId}/blockout-motion?startCandidateId=` and says what H3 would get: the take's frames, rate and seconds, any 24 fps copy, how much H3 follows (`FramesRead`: no more than it renders, on its 17k+5 grid), `<Picture 1>` the start frame, the cast after it, and the authorities that go as words. The end frame, the blockout pair, and the fixed-ending check are hidden; only the follow engine is listed; a take H3 cannot follow says why and Prepare stays disabled. `POST /api/shots/{shotId}/blockout-motion` (`BlockoutMotionService`) freezes one video packet and sends nothing: the shot's newest finished take (2-15 s), a finished start draft as `<Picture 1>` (the grey still refused), then each framed figure's character and wardrobe, then the shot's references, at most three as pictures (Character, Role, Wardrobe); every other authority and the shot's constraints go in the H3 prompt as words, in the ordinary video prompt's form. A take at another rate is re-encoded once by FFmpeg's `fps` filter (frames dropped evenly, bit-exact, silent) to a new library video; later packets reuse the copy an earlier one froze. `followBlockout` freezes the engine, take, 24 fps reference video, every picture in tag order (asset and hash), and the exact prompt; the take's hash feeds the seed. Dispatch is exclusive both ways; preflight says which pictures go and which travel as words, checks the engine and the take's hash, and asks ComfyUI, read-only, for this workflow's nodes and models. `ComfyUiBlockoutMotionAdapter` uploads the start draft, the cast, and the reference video into `workflows/h3-video-reference.json` (`MiniMaxH3ReferenceToVideo`; `ref_images.ref_image_0..3`, `ref_videos.ref_video_0` through core `LoadVideo` and `GetVideoComponents`), drops unused cast slots, persists the prompt id, and reconnects after a restart. The clip imports as a video take; promoting it to Max is refused (a canary). **Contract finding:** the node's `audio_vae` input is optional and needed only for reference audio, so the silent route loads no audio VAE and its readiness does not depend on one; the audio run stays behind D5. D: `BlockoutMotionTests` (12 tests, 31 cases): length grid, frames read, re-encode counts, refusals, prompt tags, words-only lines, converter arguments, the full packet-to-ComfyUI journey with a restart reconnect, re-encode and its reuse, the newest take after a retake with its own seed, the three-picture cap, a forged non-24 fps packet failing before any upload, the connection test, and real FFmpeg (30 fps 60 frames to 24 fps 48 frames, bit-identical on repeat); `GenerationSetupTests` (the switch); `WorkflowLibraryTests` (`reference-to-video` needs `{{REFERENCE_VIDEO}}` and `{{INPUT_IMAGE}}`); 4 unit tests for the take line and the engine list. Full backend suite 548/548 (Release); frontend `check` 121/121 unit tests; this branch's journeys (`blockout-motion`, `blockout-to-frame`, `new-angle`, `cutout`, `scene-setup`) 40/40 on desktop and tablet. Journey `e2e/blockout-motion.spec.ts` (desktop Chromium, iPad WebKit, 4/4): off on the real server, then with readiness and the plan stood in, the plan text, pictures and words, one engine chosen, no write while reading, one follow packet prepared and dispatched to its engine, a refusal disabling Prepare, untick restoring the end frame, the layout inside the dialog, and the setup switch saved. A (stand-ins on 127.0.0.1, isolated data, never the artist's ComfyUI): the scratch app on 5190 with a stand-in ComfyUI and GPT Image. Ordinary controls only: a scene with the cast pilot turning a quarter, the still rendered and approved, the take rendered in the browser and encoded by FFmpeg (desktop SH-030: 72 frames, 3 s, H3 follows 56; tablet SH-010: 96 frames, 4 s), a GPT start draft, the switch turned on in Production setup, Generate with Follow ticked. The stand-in received the start draft, two cast pictures, and the 2304 × 960, 24 fps take through `/upload/image`, a graph with `ref_image_0..2` and `ref_video_0` and the tagged prompt, and returned a 992 × 416, 24 fps clip that imported as the shot's video take and played. After a restart the take, its packet, the switch, and the clip were all there. After the words-only fix, a tablet rerun's H3 prompt carried the shot's three authorities as words, each with its locked rule, and its three constraints, and the journey now asserts that every authority on the shot reaches H3 as a picture or as words. Sabotage, each restored byte for byte. Service, 38 caught: H3's length rounds down; frames read ignores the shot length; a take at another rate is not counted at 24 fps; a take over 15 s is accepted; the prompt never names the take; the cast is numbered from Picture 1; a style travels as a picture; the service ignores the off switch; the engine ignores the off switch; the grey still can be Picture 1; an older take is followed; more than three cast pictures are sent; a take is re-encoded again on every prepare; words-only authorities are not sent; the shot's constraints are not sent; words-only lines are left out of the prompt; the converter blends instead of dropping frames; the cast is uploaded in reverse; the start draft is sent as the reference video; the ordinary video prompt is sent; a restart submits again; unused cast slots are left in the graph; another engine can make a follow-motion video; the follow engine makes ordinary videos; a non-24 fps copy reaches H3; the brief forgets the take; the seed ignores the take; the cast order is the shot's, not the take's; a canary take is promoted to Max; preflight passes another engine; preflight trusts a changed take; preflight checks another workflow; an older caller turns it off; an outside setting does not lock the switch; the connection test leaves the route out; a reference workflow needs no take; the route ships switched on; the workflow feeds the start draft as the video. Browser (in a scratch clone), 18 caught: how much H3 follows is left out; the 24 fps copy is not mentioned; the follow engine is listed with the others; Follow is offered while the route is off; the end frame stays while following; following prepares an ordinary packet; a refused take can still be prepared; the plan is read for another start frame; the pictures are not a labelled list; words-only authorities are hidden; the engine list ignores Follow; turning Follow on keeps the old engine; the proof line forgets the take; a refusal gives no reason; Save drops the follow switch; the follow switch is not a change; the follow choice spills past the dialog; WebKit squeezes the checkbox to nothing. Findings: the real-app check showed that the dialog's and preflight's "words only" authorities were not in the H3 prompt at all (an earlier test even asserted their absence); they now are, with the shot's constraints. The sweep showed the copy's own hash lookup was dead (the content-addressed library already returns identical bytes as the same asset; removed), and that a retake, the cast cap, the seed, the lock, and the workflow rule had no test; each has one now. Clean-clone gate at `67fd40a` (2026-12-10), with only `npm audit` skipped as at B03 (cross-spawn via eslint, the same lock file as `main`): `npm run check` 121/121 unit tests with typecheck, lint, and format; bundle build; release audit; Release `--warnaserror` rebuild, 0 warnings; backend 548/548; script and Python tests (one GPU smoke test skipped); no vulnerable NuGet packages; journeys 230 passed, 6 skipped, 16 failed. The 16 are the ones recorded at `e0ae6d0`, and none touches follow-motion code. A first full backend run in the working tree was discarded: the sabotage sweep's last case had left its build in the Release output, and one workflow-rule test failed against it; the suite passed after a clean rebuild. Not run: L (three canary runs, each asked for first) and V (the artist's verdict); D5 is open. **Live (L) attempts, 2026-12-10**, in the artist's app on 5179, on the SH-010 take (job `1574f42f`, 3840 × 1608, 96 frames) with start draft v7, Low. (1) Job `32df5a1b`: ComfyUI refused the prompt, "Required input is missing (audio_vae)", and nothing was queued. Fixed in `1ad049f`. (2) Job `9877b31f`: stalled at H3's text encoder for 25 minutes, with the GPU full and memory spilling into shared memory. It ended, with the artist's OK, by stopping the ComfyUI process Framewright's session had started; the job then failed honestly ("No connection could be made"). (3) Job `7241dcc1`, on a fresh ComfyUI and the fixed build: the same stall. Cause and fix: see the second finding under B09. The workflow now scales the take to the generation's canvas, and `AFollowMotionVideoSendsTheTakeAsVideoOneTheDraftAsPictureOneAndTheCastAfterAndReconnectsAfterARestart` fails without it. (4) Job `8858cb67`, 2026-12-11, on `534e9aa`: completed in 228 s, with the text encoder taking 23 s and sampling 20 steps at 6.6 s each. 992 × 416, 96 frames, imported as shot v10. ComfyUI was started fresh, as Framewright's session starts it, with `--disable-smart-memory --reserve-vram 2`. Shared GPU memory peaked at 2.5 GB, with no stall. Ennix walks from the right third to just past the centre, and Remora turns from the hauler to face him, as in the blockout take and the shot's action. The two-frame take from the same drafts has no turn. The camera holds, the dusk light and the painterly look of the start draft hold, and so do both identities. **L: PASSED** for the silent route (one canary). V: NOT RECORDED. (5) LAB-015 "Wonder at the Lantern" (The Lantern Trial - Shape Lab), 2026-12-11, on `21c2e05`: a camera move past still figures. Mara and both wardens hold, and the shot camera travels from the hall's symmetrical wide to a close-up of her face; such a take was refused until `21c2e05`. Start frame: the artist's hall picture (shot v1); pictures Mara Vey, Keeper Field Coat, Lantern Wardens; Low. Job `ee9184c8` (120-frame take, 292 s) followed the wide, the warden wipe, the orbit, and the reveal, but the lantern stand-in stood between the camera and her face at the end, and her face drifted from her reference. With Mara turned and the end camera moved, job `4ce8c184` (305 s) cleared the lantern but H3 reads only 107 of 120 frames, so the settle on her face was never seen. With the shot cut to 107 frames and the arc moved round her left side, job `4814b2a2` (313 s, 864 × 480, 107 frames, shot v10) holds the whole move: the wide, the left warden passing, the arc, the lantern sweeping past as a foreground wipe, and a close-up of her face in wonder with the teal scarf and dark curls. Her skin is paler than her reference's. Two runs stalled at the first sampling step, at about 99 W with 3 GB in shared memory: `ac8fc773`, the third H3 run in one ComfyUI process, and `e7ffb62a`, even after `/free`. Each ended, with the artist's OK, by restarting the ComfyUI process this session had started; the jobs then failed honestly ("No connection could be made"). The stalls followed ComfyUI's margin, not the take: started with `--reserve-vram 2`, ComfyUI loaded 17.0-17.5 GB of H3 and kept 0.5-0.7 GB for the render; with `--reserve-vram 4` it loaded 15.6 GB and the same 107-frame take ran at 9.9 s a step at about 435 W. **Stall guard** (`33c3f98`): both H3 engines' preflight reads ComfyUI's `/system_stats` (read-only) and shows a Review line, never a block, when a GPU under 48 GB keeps less than 4 GB free; a render that has said nothing for two minutes says "no update for N min" in place of a stale time left; the ten-minute warning names the launch setting; a scale node before sampling reads "Preparing the frames" at 48% instead of parking the bar at 79% for the whole render. D: 5 new tests in `ComfyUiLiveFeedbackTests` (the margin rule, its preflight line at 2 and 4 GB, the quiet note, the scale stage) and assertions in `BlockoutMotionTests` (the follow engine asks) and `NewAngleTests` (a picture route does not); full backend suite 558/558. Sabotage, 15 caught, each restored byte for byte: 2 GB counts as enough; the `=` spelling is not read; the first setting wins; a big card is judged by its margin; a CPU device is judged; too little margin blocks the render; preflight never asks; picture routes ask; the follow engine does not ask; a quiet render shows a stale time left; a disconnected watch claims quiet; a scale before sampling jumps to 79; a late watch ignores the decode; the follow node is a plain render; the warning leaves out the fix. The CPU case first slipped through (its test device had 0 GB) and now uses the computer's memory, as ComfyUI reports it. A (actual app, live ComfyUI read-only): the LAB-015 dialog showed "ComfyUI keeps GPU memory free for H3: ComfyUI keeps 4 GB of this 24 GB GPU free (--reserve-vram 4)", with nothing dispatched. L for the follow route: PASSED again, on a camera move (one more canary). V: NOT RECORDED; the artist has the three takes. (6) The High pass of take 3, 2026-12-11, on `50441eb`, with the artist's OK: the same start frame, pictures and 107-frame take, through the ordinary dialog, whose preflight passed all ten lines, including the new GPU-memory line. Job `0c102bc1` (shot v11, Working) ran 554 s with no stall: ComfyUI kept 12.8 GB of H3 on the GPU and 7.2 GB in system memory, and sampled 24 steps at about 19 s each; the phase read "Loading the frames" at 48% before sampling, not 79%. Output 1920 × 1080, 107 frames, untagged like every non-Max take. H3 kept the move's beats (the symmetrical wide, the push past the left warden, the arc, a front close-up of her face in wonder) but not its path: it came round her right side, not the left the take blocks, so the lantern sits at frame right in the middle of the shot and leaves the frame before the close-up instead of ending at frame left. The lantern never passes between the camera and her face, the flaw of the Low pass. Her skin is still paler than her reference, her face is not lit blue as briefed, and her reaching hand reads half white for about a third of a second. L: PASSED again on High. V: NOT RECORDED. **Verdict, 2026-12-11: POSITIVE for the route without audio.** Asked "Is your verdict on the follow-motion route positive, so that I build Max support for follow-motion takes and then run LAB-015's v11 as a Max pass?", the artist answered "Yes, build Max". The voice-line run still waits on D5, so B09 stays `CONTRACT_VERIFIED`. B10 follows. |
| B10 | VERIFIED | **Max for follow-motion takes**, `a381ce7` (server) and `23f64a8` (client). The canary refusal is gone. A follow take's Max packet copies the frozen `followBlockout` section, so dispatch sends it only to the follow-motion engine; **Promote {quality} take to Max** asks that engine for a follow take and the ordinary H3 engine for any other. Promotion skips the saved-endpoint comparison for a follow take (its start frame is its frozen `<Picture 1>`, checked by hash at dispatch). The packet froze the take's cast and the shot's references as one list, so the endpoint derives the cast again from the take's frozen scene still (`BlockoutMotionService.CastReferenceIdsAsync`), and the frozen list must equal that cast plus the shot's references now, at the versions frozen; without the cast a follow take is refused. Review finding before commit: the first version accepted any frozen reference as cast, so a reference the artist dropped from the shot after review would still have gone into the Max render; fixed and tested. D: `AReviewedFollowMotionTakePromotesToMaxOnItsOwnEngineWithItsFrozenTakeAndIsDeliveredInRec709` (a follow High take on a non-current draft, as v11; refused on the ordinary engine and while switched off with nothing sent; refused after a cast version moves, a reference is gained or dropped, or without the cast read again; then 32 steps, the Max canvas, the delivery size, the same prompt, seed and take bytes, and one Rec.709 conversion that becomes the production take), and the ordinary promotion test now refuses a take whose saved endpoints moved. Backend 559/559 on a clean build; frontend `check` passes; `e2e/blockout-motion.spec.ts` 6/6 on desktop Chromium and iPad WebKit, including the promote request's engine for a follow and an ordinary take. Sabotage, 10 caught against the final code, each restored byte for byte: the canary refusal back; follow takes held to the saved endpoints; every take exempt from them; the Max packet drops `followBlockout`; dispatch lets another engine make a follow video; the cast left out of the reference check; the frozen list trusted as the cast; no cast read again; the cast without wardrobe; the button sends the ordinary engine. Release audit passes. A (actual app, 5179, LAB-015): **Promote High take to Max** on v11 returned 202 on ComfyUI H3 · follow blockout motion. A first click while the restarted server was still building was refused by the network and created nothing (checked: no new job). L, 2026-12-11, with the artist's OK ("Yes, build Max"): job `ca09344c`, packet `5543db89` (`promotedFromJobId` `0c102bc1`), ComfyUI prompt `27044747`: 32 steps, H3 canvas 1152 × 640, output scaled to 1920 × 1080, prefix `h3-follow-max`, v11's seed, start frame asset `30f64b5e`, the same three cast pictures and the same 107-frame take. ComfyUI at `--reserve-vram 4` sampled 32 steps in 10 min 43 s (about 20 s a step, about 7.1 GB offloaded, about 420 W, no stall), 12.6 min in all. The production take (asset `5a239da0`, shot v12, Working) is 1920 × 1080, 24 fps, 107 frames, tagged BT.709, silent. My reading, not acceptance: the same path as High, frame for frame; the hand's white flash is shorter (gone at frame 66, still pale at 72); her skin is warmer and closer to her reference; her face is still not lit blue, and the arc still comes round her right. Files (git-ignored): `artifacts/blockout-to-frame/lab015-h3-max-take3.mp4`, `lab015-take3-high-vs-max.mp4`. L: PASSED. V: APPROVED, 2026-12-11: the artist answered "Approved." and **Approve max video** was pressed on that word; LAB-015 is Ratified with v12 as its production video. A 15 s social cut of the shot's making (LAB-010's sketch and drafts, the blockout take, the Max take) is `artifacts/blockout-to-frame/lab015-social-15s.mp4`. Full gate, 2026-12-11: `scripts/verify.ps1` passed whole (exit 0) in a clean clone at `c9bac6e`, the merge of GitHub's `main` (65 commits through #63) into this branch, with three conflicts resolved by keeping both sides (`api.ts`, `AssetWorkspace.tsx`, `studio.css`). `npm audit`: 0 vulnerabilities, now that #63 patched cross-spawn, so nothing was skipped. `npm run check` 156/156 unit tests with typecheck, lint, and format; bundle build; release audit; Release `--warnaserror` rebuild, 0 warnings; backend 583/583; script and Python tests (one GPU smoke test skipped by its own guard); no vulnerable NuGet packages; journeys 268 passed, 8 skipped, 0 failed. The 8 skip by their own conditions: six are desktop-only proofs and two need a RAC GPU guard. The 16 journeys that failed at `e0ae6d0` all ran and passed. |

### Next action

The branch is merged with GitHub's `main` at `c9bac6e` and the full gate
passed there (B10 row). At the artist's word it went up as pull request #64
into `main`, to land there once CI passes. CI's first browser run failed one
tablet journey (`scene-setup.spec.ts`, the image card's cutout): clicking
Focus can scroll a tablet's page, so a click at a corner measured beforehand
missed the stage. `600b2f5` clicks the stage element itself, which brings it
into view first. The next run's browser job ran out of its 45 minutes because
the Ubuntu package mirror took 22 minutes to install the browsers; no
journey had failed by then.

The artist's front-end QA of B01-B10 on this branch (section 6), with no
provider needed except where it says so.

The live canaries for B03, B08, and B09 ran on SH-010 on 2026-12-10 and
2026-12-11 (ledger rows). Owed now: the artist's verdict (V) on the two
Codex drafts, the two-frame take, and the follow-motion take, which are in
the project as shot versions v7, v8, v9, and v10. A new end draft, now that the
contract places Remora turned, is optional and asked for first. The run with
the voice line waits on D5. The passing follow-motion run had both the
scaled reference and ComfyUI started with `--disable-smart-memory
--reserve-vram 2`, so it does not show which of the two was needed. The
stalled runs had neither. LAB-015 then showed that 2 GB is not enough: two
H3 Low takes stalled with it and rendered with `--reserve-vram 4` (B09
attempt 5), and the preflight now says so before each H3 render.

B06's live work, owed and each asked for first: the base model is the
Qwen-Image-Edit 2511 that the shipped workflows already use. The one new file is
`qwen-image-edit-2511-multiple-angles-lora.safetensors` from
`fal/Qwen-Image-Edit-2511-Multiple-Angles-LoRA`: 295 MB, Apache-2.0, SHA256
`42426ded4e25fd22879d9e198b857556445ef4ca56e8da3246d0345155bb6765` (also from
its file page). Its model card's prompt is `<sks> {azimuth} {elevation}
{distance}`: eight azimuths in 45-degree steps from front view, four
elevations (low-angle, eye-level, elevated, high-angle), and three distances
(close-up, medium shot, wide shot). ArtCraft calls the same pairing through
fal's `qwen-image-edit-2511-multiple-angles`. Then one canary turn (L) and the
artist's judgement of identity and look (V).

B05's live work, owed and each asked for first: install
`background_removal/birefnet.safetensors` from `Comfy-Org/BiRefNet` (444 MB,
MIT, SHA256 `9ab37426bf4de0567af6b5d21b16151357149139362e6e8992021b8ce356a154`,
from the Hugging Face file page on 2026-12-10, to be checked against the
download), then one canary cut out (L) and the artist's look at the edges (V).
ComfyUI needs 0.21.0 or later for the core background removal nodes.

B07's physical stylus check is owed: posing a figure with a pen on the
tablet.

B04's actual-host check (H) is owed: a real WebMCP host stages a cast plan,
the artist reviews and builds it, and the director context reads it back.


## 6. Artist front-end QA (B01-B10)

Run the app on this branch as usual (port 5179), restarted so the server has
B09, and use a project where new scenes and drafts are welcome: nothing below
changes approved work. Check each step on the desktop and on the iPad. Look
for: you can find each control, its words make sense, nothing spills out of
its panel, the keyboard and touch both reach it, nothing is sent before you
press a Generate or Render button that names the engine, and every refusal
says why.

**No provider needed**

1. **Cast (B01).** Scene, **New scene**, **Add person stand-in**. **Identity**
   offers Unique person, Exact character, and Anonymous; Exact character adds
   **Character** and **Appearance** pickers. **Add image card**, then **In the
   finished frame**: keep it as the background plate, or replace it with the
   subject it stands in for. Save, reload: everything is kept.
2. **Pose (B07).** Select a person. Under **Pose joints**, pick a **Joint** and
   turn it (5-degree steps), or use **Pose** in the view. The words under it
   change to "Custom pose from ..."; **Reset to** the preset undoes it. Save
   and reload.
3. **Blocking contract (B02).** **Render still for review** (rendered in the
   browser), then Shot: the blocking panel says what the generator will be
   told, exact words included, and which references go as words only. An
   older still keeps its own words.
4. **Render from blockout (B03).** The same panel lists each engine with what
   it would receive and, when it cannot start, why. Without a configured
   engine, nothing can be pressed by mistake.
5. **Animated take (M17, needed by B09).** In Scene, choose the **Scene shot**
   and **Render animated take** (browser and FFmpeg only). The shot gets an
   exact-frame take in Shot review.
6. **Production setup switches.** **Cut out backgrounds with ComfyUI**, **See
   pictures from a new angle with ComfyUI**, and **Follow blockout motion with
   ComfyUI H3 (experimental)** are off by default, save with the rest, and
   survive a reload. Once one is on, the ComfyUI connection test lists its
   workflow and any missing files.
7. **Cut out (B05) and New angle (B06).** Assets, open an image. The inspector's
   **Cut out** says whether it can run and names what ComfyUI lacks (**Check
   again** to recheck). **New angle** sets a view on the orbit (buttons, arrow
   keys, or Turn left/right), with Tilt and Zoom, and asks which shot the
   draft is for; **Generate new angle on {shot}** is the only send.
8. **Follow blockout motion (B09).** With its switch on, Shot, **Generate video
   from this image**, then **Follow the animated blockout take
   (experimental)**. It says how long the take is and how much of it H3
   follows, which pictures H3 gets and in what order, and what goes as words
   only. The end frame and **Use blockout pair** hide while it is ticked and
   come back when it is unticked. **Review Low settings** prepares the packet;
   nothing is sent until **Generate**.
   A finished follow take shows **Promote {quality} take to Max** (B10); it
   renders the same take again on the follow-motion engine.
9. **Without an agent (B04).** The app works with no WebMCP host; casting by
   hand gives the same result as an agent's plan.

**Needs a provider or the GPU (each run asked for first)**

- B03: a draft from each engine; the painterly look held.
- B08: **Render end to match** with a **Start draft to match**, then **Use
  blockout pair** and a video from the pair.
- B05 and B06: after the model downloads you approve, one cut out and one turn.
- B09: the canary in section 5's next action.
- B10: one follow take promoted to Max, then **Approve max video** if it is
  good enough.
