# Framewright implementation handoff

## Rig & Animate (2026-12-28)

- **What.** **Animate** in the rail (`/animate/<asset id>`): pick a character,
  rig it through the existing compiler job, bend it through test poses, play
  stock motions, and make a motion by dragging hands, feet and hips into key
  poses. Goal and evidence: [rig-and-animate.md](goals/rig-and-animate.md).
- **Engine.** `Services/Characters/`: `SkinnedModel` reads the GLB within
  limits, `HumanoidMap` finds the body in a skeleton's names, `CharacterBody`
  solves poses, `CharacterMotions` holds the built-in ones, `CharacterChecks`
  measures, `CharacterPicture` draws clay sheets on the processor (no GPU or
  browser), and `MotionClipWriter` saves. `CharacterStudio` is the one service
  behind the page, `/api/characters` and `CharacterMcpTools`.
- **A saved motion** is an ordinary clip GLB on the character's exact skeleton,
  with its key poses in `asset.extras.framewrightMotion`. No schema change.
  A clip bound to a scene with root motion **Offset** puts every joint within
  1 mm of where the page showed it.
- **Motions that go somewhere.** `CharacterGaits` works out the stock walk, jog,
  start, stop and changes of pace (curves adapted from Gait Motion, credited in
  `THIRD_PARTY_NOTICES.md`). The hips really travel and each foot is planted at
  one place, so `BakedMotion.Journey` is non-null and the page, the pictures and
  the loop check follow it. `MotionClipWriter` puts the travel on every topmost
  bone, because a scene reads it from the first. `GlbClipSummary.SharedTravel`
  marks such a clip, and a new binding of it starts at motion version 3.
- **MCP.** `list_characters`, `get_character`, `get_character_motion`,
  `check_character_rig`, `look_at_character`, `pose_character`,
  `measure_character_motion`, `save_character_motion`, `list_character_notes`,
  `preview_character_joints` and `suggest_character_joints`. Two write: a motion
  that waits for review, and a suggestion kept as a note until the artist tries
  it. None rigs, approves, closes a note or replaces anything.
- **Putting a rig right.** `RigRepair` says which joints can be placed;
  `CharacterStudio.PlanRepairAsync` finds the nearest version without a
  skeleton, checks it is the same mesh, and freezes `RigRepairPlan` into the
  ordinary rig job, so the compiler starts from that version and the result
  stacks as a candidate. With joints, the job writes `placed-joints.json`
  (`reference-asset-compiler.placed-joints.v1`) and passes `--joints`; that is
  offered only when the compiler's rig stage lists the schema in `accepts`
  (`rigTakesJoints`). Without joints, every joint is found again, which any
  compiler version can do. Clips are tied to a skeleton's exact rest pose, so
  motions saved for the old rig stay with it.
- **Notes** are ordinary asset review notes with a nullable `Context` (schema
  v39): part, pose or motion, moment, who wrote it, suggested joints.
- **Boundaries.** Humanoids only. The stock motions are made from key poses,
  not captured. Putting captured clips on any rig is retargeting, and needs a
  compiler stage that does not exist yet. The rig check samples the test poses;
  it does not replace looking, or a last check in the engine a game ships on.

## A turned part swings on its own hinge, and saved swings stay as they were (2026-12-22)

- **Defect.** A rigid part's pivot is entered in the object's own space, but the
  viewport and the service both read it along the scene's axes, so a turned or
  stretched door swung about a point off its face.
- **Rule.** `RigidMotionSampler.cs` and `rigidMotion.ts` read the pivot and the
  axis as the object's own (`motionVersion` 2). The viewport, the motion sample
  and evaluation, and a still's blocking contract all use it.
- **Saved scenes.** Migration `20261222-rigid-part-own-hinge-v40`, with a
  pre-migration backup, adds `SceneInstances.MotionVersion` (existing rows 1) and
  carries each swing over with `RigidMotionSampler.OwnHinge`: the pivot turned and
  scaled back into the object's space, kept only if both versions agree at 33 times
  through the swing. That is the usual result for an object turned only about its
  swing axis, stretched or not. A swing with no such pivot, on an object tilted off that
  axis, stays version 1 and keeps the old arithmetic. Scene versions are not raised,
  because an approved still can only be rendered while its scene's version matches.
- **Packages.** An import runs the same conversion. The package schema is unchanged.
- **Finished stills.** `SceneShotBindings.SnapshotJson` is never rewritten. A frozen
  swing with no version is version 1, so its blocking words do not change.
- **Editing.** The Motion inspector labels a version 1 pivot as along the scene's
  axes and offers **Use the object's own hinge**, which can move the swing and is
  kept only by a save. A save that omits the version is version 1, since it comes
  from a page opened before the upgrade, which draws every swing that way.
- **Proof.** `RigidHingeUpgradeTests` (old-schema upgrade, package import, save rules,
  a still of a turned and stretched door) and `RigidMotionPivotTests`, against numbers
  and words recorded from the build before the change; `rigidMotion.test.ts`; and two
  journeys in `scenes.spec.ts` on desktop and iPad.
- **Limits.** A package made by this version and opened in an older Framewright plays
  a turned or scaled object's swing under the old reading. A page left open across the
  upgrade does the same if it reads a converted scene again before it is reloaded, so
  a still rendered from it then would show the swing in the wrong place. The service
  cannot tell such a page from a new one; reloading is the cure.

## 3D views come back after a graphics reset (2026-12-19)

- **Why.** A driver update, a driver reset or WebKit evicting an old context
  takes a view's WebGL context away. Three.js already asks for it back and
  rebuilds its own state, but the model and scene views draw only on demand, so
  the stage stayed blank until the view was reopened, and the model view's
  room (a render target) was gone for good.
- **Restore.** `src/graphicsReset.ts` listens on each view's canvas, prevents
  the loss, and reports `lost`, then `stalled` after 3 s. On restore
  `ModelViewer` draws its room again and redraws; `SceneViewport` redraws.
  Both draw from the model, materials, camera, look and selection still in the
  page, and neither fetches the model again.
- **Reopen.** While stalled, `GraphicsResetNotice` offers **Reopen view**: a new
  renderer and canvas for the same scene graph and camera; the scene's handles
  move to the new canvas. A refused new context says so and keeps the button.
  The lost canvas is hidden, so the stage stays dark rather than white.
- **Honesty.** A scene still is refused while its context is lost instead of
  encoding a blank PNG. The views stop listening before the unmount's
  `forceContextLoss()`, which still runs only on unmount.
- **Proof.** `graphics-reset.spec.ts`, desktop Chromium and iPad WebKit, with
  `WEBGL_lose_context`: picture, camera, light, selection, handle position and
  drag, no model download, and a count of every `loseContext()` call. On the
  original views it fails in both browsers, whose stages stayed blank after
  the context came back. `unit/graphicsReset.test.ts` covers the watcher.
- **Not covered.** The shared poster renderer (`modelPoster.ts`) has no such
  handling, and a poster made while its context is lost may be stored blank.
  A real driver reset was not reproduced; the loss is the browser's own
  synthetic one, which sends the same events.

## A long scene name no longer pushes the iPad stage off screen (2026-12-19)

- **Defect.** The list of scenes in the scene header is as wide as its longest
  name. On an iPad in portrait one long name made the header wider than the
  screen, and the whole scene widened with it: the stage and Save ran past the
  edge (the stage ended at 977 px on an 834 px screen), and the stage changed
  size each time Save changed its label between saved, unsaved and saving.
- **Fix.** The scene workspace is one screen-wide column. The scene name and
  the scene list shorten to fit; the buttons keep their labels on one line.
  Desktop is unchanged where the header already fitted.
- **Why the journeys cared.** Playwright's WebKit 27.2 (Playwright 1.64.1, on
  Windows) never shows a WebGL canvas again once its size changes after it was
  first shown, although its drawing buffer still holds the right picture; a
  bare page with one canvas does the same. An iPad journey that read the stage
  after such a resize saw an empty stage, depending only on which scene names
  earlier journeys had left in the shared database.
- **Proof.** `scenes.spec.ts`, "a long scene name keeps the stage and Save on
  screen": it failed on iPad before the fix and passes on both projects after.

## One hosted route for any destination (V01b follow-up, 2026-12-18)

- **Contract.** A hosted video destination implements `IHostedVideoDestination`
  (profile, wording, readiness, tags and prompt, owned video ids, and a session
  that uploads, submits, polls and fetches) and is registered with
  `AddHostedVideoDestination<T>()`. `HostedVideoAdapter<T>` is the one runner:
  approval bound to the reviewed digest, owned jobs saved at each stage,
  reconnect after a restart without resending, "may have received it" instead
  of a blind resend, a download size limit, and muted, unpromoted, stale-aware
  imports.
- **Routes.** `POST /api/shots/{id}/hosted-video/{profileId}` and
  `GET /api/shots/{id}/hosted-takes`. `/muse-video` and `/muse-takes` remain for
  Meta. Packets save under `hostedVideo`; older `museVideo` packets still read.
- **Meta** is the first destination, off by default, key slot unchanged.
- **Adding a destination** means a new `IHostedVideoDestination` and a profile,
  not a new route or panel. `DirectedPerformanceHostedSeamTests` shows a
  test-only destination through the whole flow with Meta unregistered.
- **Not proven:** any live hosted call; each real destination needs its terms
  and the artist's go-ahead.

## Motion packages for game engines (G02, 2026-12-18)

An approved P04 motion candidate can be exported as a
`framewright.motion-package/1` folder for a game engine. This is separate from
"Ship to game": `ShippingService` and its `framewright.bundle.v1` shipments are
unchanged, and a motion package carries no bundle manifest.

**Manual path.** Scene → select the actor → "Game-engine package" (under the
Motion inspector; it opens on demand). Choose an approved attempt, name the clip
for the engine, give each free event a kind (gameplay, audio or fx; the
contact's edges are fixed), and press "Export for a game engine". When the row
says "Packaged and verified", "Download package" gives `<package_id>.zip`.

**Ownership.** The compiler builds the package: RAC's `motion-package` stage
(`reference-asset-compiler.motion-package-request.v1` →
`...motion-package-receipt.v1`) makes the Unreal-target rig and clip FBX, the
clip GLB, exact events and the contact weight curve from the candidate's own
receipt. Framewright asks for it through `ICompilerGateway.RunStageAsync`,
then checks and records it: package-relative paths, sizes and hashes,
path-free provenance, and the licence evidence. Framewright does not build FBX
or curves itself.

**Server.** `MotionPackageExportService` with its own runner and signal
(`MotionPackageExportRunner`, `MotionPackageExportSignal`); table
`MotionPackageExports` (migration `20261218-motion-package-exports-v38`, with a
pre-migration backup); routes:

- `GET /api/motion-candidates/{attemptId}/motion-packages`: what can be packaged
  (or why not), the exact events, and the attempt's packages.
- `POST /api/motion-candidates/{attemptId}/motion-packages`: `{ clipName, eventKinds, idempotencyKey }`.
- `GET /api/motion-packages/{exportId}`: one export.
- `GET /api/motion-packages/{exportId}/download`: the zip (Completed only; every
  file is re-hashed first).

**Rules.**

- Only an Approved, Completed attempt whose clip asset, stored bytes, candidate
  file, candidate receipt and licence evidence still hash to the approved values
  can be exported. The gate is checked on read, on request and again when the job
  starts.
- An export is immutable. The same inputs (attempt, clip content, receipt,
  library, licence evidence, profile, curve, clip name and every event's kind and
  time) return the same export and the same hashes, and nothing runs. A changed
  input makes the next revision of that clip id in the project; package ids are
  `fw-<12 hex of the attempt>-r<revision>`.
- Framewright records a package only if the receipt answers its own request id,
  claims no human approval, names the manifest by its hash, and the manifest
  holds exactly the clip, revision, events, kinds, times, contact and curve asked
  for, with every file bound, inside the folder, and free of workstation paths or
  the user name. Anything else is Failed and not recorded.
- After a restart a Queued export is Interrupted. A Running one is adopted only
  if its own receipt answers its own request id. Nothing is resubmitted.
- Exports are project-scoped and are deleted with their project. The browser is
  told package-relative paths and hashes only.

**Stand-in.** `scripts/e2e-compiler-stub.ps1` answers `motion-package` for the
browser journey with labelled stand-in FBX text, the candidate GLB and a curve.
It does not enforce the licence policy.

**Tests.** `DirectedPerformanceG02MotionPackageTests` (7),
`directed-performance-g02.spec.ts` (desktop and tablet), and the opt-in
`DirectedPerformanceG02RealCompilerTests`. The opt-in fact needs the P04
variables plus `FRAMEWRIGHT_G02_PYTHON` (the Python that runs RAC's
`scripts/anim/motion_package.py verify`); `FRAMEWRIGHT_G02_EVIDENCE` keeps its
zips and receipts:

```powershell
$env:FRAMEWRIGHT_P04_RAC_EXECUTABLE = '<a command that runs rac from that checkout>'
$env:FRAMEWRIGHT_P04_RAC_CHECKOUT   = '<a RAC checkout at main 26a6025 or later>'
$env:FRAMEWRIGHT_P04_BLENDER        = '<Steam>\steamapps\common\Blender\blender.exe'
$env:FRAMEWRIGHT_P04_LIBRARY        = '<UAL1 Standard>\Godot\AnimationLibrary_Godot_Standard.glb'
$env:FRAMEWRIGHT_P04_LICENSE        = '<UAL1 Standard>\License.txt'
$env:FRAMEWRIGHT_G02_PYTHON         = '<Python 3.12>\python.exe'
dotnet test tests/StoryboardStudio.Api.Tests --filter "FullyQualifiedName~DirectedPerformanceG02RealCompilerTests"
```

**Requires.** RAC with the `motion-package` stage: RAC `main` from `26a6025` (2026-12-19), which also offers `animation-sequence`. Framewright is checked against that revision: on 2026-12-19 this fact and the P04 one both passed against a clean checkout of it. Without the stage the panel says the compiler "has no motion-package stage" and nothing is queued. With `animation-sequence` as well, the packaged clip is the assembled performance, and its events sit on the performance's own times; the opt-in fact asserts both modes exactly.

**Known limits.** No assistant (MCP/WebMCP) tool for the export; one clip per
package; download only, no "open folder"; the compiler's `package-work` folder
(Blender export reports) stays beside the package in the data root; no human
verdict or cooked playtest of the exported motion yet.

## Continuous performance: one assembled clip from the whole plan (P04, 2026-12-18)

- **What changed.** A motion candidate used to compile only the span that
  held the contact. Used, that clip played from frame 0, so on HALL-010 every
  beat landed 27 frames early and nothing outside the reach moved. When the
  compiler offers RAC's `animation-sequence` stage (reading
  `animation-sequence-request.v1`), an attempt now compiles the whole checked
  plan into one clip, "Directed performance", which plays from performance
  frame 0 with every beat on its own frame.
- **Chain.** The attempt runs three stages:
  - `animation-recipe` binds every distinct clip of the plan at the
    performance's rate (not the library's sample rate), with no events;
  - `animation-sequence` places each span from frame 0, blends each overlap
    and measures every hand-over;
  - `interaction-candidate` holds the contact on the assembled clip at
    `clip_start_frame` 0.

  The sequence request sends each beat in the source seconds of the span that
  plays it (when spans overlap, the incoming one), `root_driven` when any span
  declares travel (otherwise `in_place`), and the rig's feet for measuring.
  All three requests are frozen under the attempt's directory before dispatch.
- **Plans.** Assembling adds two rules: the plan starts at frame 0 (an Idle
  can fill the wait), and every span starts on a whole source frame. In both
  modes no frame may blend three actions. Beats outside the plan are noted,
  and after the last span the actor holds the plan's last pose.
- **Validation.** The sequence receipt is checked before the contact is
  asked for, again at delivery and on adoption after a restart:
  - schema, operation, version and request id;
  - the request, input recipe and output recipe hashes;
  - the rate, with no retiming, and start frame 0;
  - the total frames, and every span placed;
  - every beat on its own frame;
  - the skeleton kept exactly, with no animated non-joints;
  - the GLB and FBX round trips;
  - one passed hand-over per pair, and the overall pass;
  - `human_approved` false.

  A failed check stops the attempt with nothing imported. A compiler refusal
  is stored in its own words.
- **Review.** The Motion candidate panel shows each hand-over under the
  contact numbers, labelled as measured and not reviewed: the pose gap at the
  blend's start and end, the worst velocity jump beside what the source clips
  reach on their own and the limit, the feet planted in both and their slide,
  the root gap and heading, and the verdict. Use binds the assembled clip from
  frame 0. Approve, reject, one correction and idempotent Use are unchanged. A
  correction keeps its attempt's mode, and a correction of an assembled
  attempt is refused (503) when the compiler can no longer assemble.
- **Without the stage.** The compiler is feature-detected. A compiler without
  `animation-sequence`, or with one that is unavailable or reads another
  version, gets the old single-span attempt. The panel says why ("This
  compiler has no animation-sequence stage, so it cannot assemble the whole
  plan."), followed by the old note.
- **Storage.** There is no migration. The new frozen and result fields are
  optional members of the JSON text columns, and attempts recorded before
  this change read as the single-span attempts they were.
- **E2E stand-in.** `scripts/e2e-compiler-stub.ps1` answers
  `animation-sequence` with fixed plausible numbers from the UAL1 chain
  proof. `FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1` leaves the stage out;
  `FRAMEWRIGHT_E2E_RAC_REFUSE_SEQUENCE=1` refuses it. The fallback journey
  `e2e/directed-performance-p04-fallback.spec.ts` is opt-in.
- **Real compiler.** The opt-in fact `DirectedPerformanceP04RealCompilerTests`
  (`FRAMEWRIGHT_P04_*`) needs a RAC build with `animation-sequence`: RAC
  `main` from `26a6025` (2026-12-19). It now requires a successful Use: the
  candidate keeps the actor's skeleton fingerprint, and grip, knock and
  release play on frames 42, 48 and 60. This was the previous entry's "not
  proven" item; it passed with CC0 UAL1 on Blender 5.3 CPU.
- **Not proven:**
  - human review of any assembled motion;
  - `root_driven` travel, and spans that start into their clips, against the
    real compiler (unit-tested only);
  - the stand-in's hand-over numbers, which are fixed, not measured.

## Motion candidates from a cleared library (P04, 2026-12-18)

- **Action library.** Nine actions (idle, approach, stop, look, reach, grip,
  release, step back, pivot), covered by server-side cleared libraries in
  `Integrations:ReferenceAssetCompiler:MotionLibraries` (clip, in and out
  points, entry and exit feet, speed, loop, events, library and licence
  hashes). An action is unavailable, with its reason, when nothing cleared
  covers it, a hash fails, the rig or rate is unknown or the compiler lacks a
  stage. The browser never sees a path. Feet, speeds and events are labelled
  declared, not measured.
- **Plans.** One to four spans in start order; each pair must overlap by 1 to
  round(0.5 s × fps) frames. A gap, an exact touch, a long overlap, a nested
  span or a foot mismatch is refused by pair. The held contact must lie in one
  anchor span, outside its blends. RAC has no multi-clip assembly, so only the
  contact span is compiled, and the panel says so.
- **Owned attempts.** Table `MotionCandidates` (migration
  `20261217-motion-candidates-v36`, pre-migration backup, project filter).
  The server freezes both RAC requests under
  `{dataRoot}/motion-candidates/{id}/`, persists the attempt as Queued, then
  signals `MotionCandidateRunner`, which runs `animation-recipe` and then
  `interaction-candidate` through `ICompilerGateway`. Stale versions are 409;
  a repeated key returns the same attempt, another body under it is 409; a
  missing compiler or stage is 503 and queues nothing. On startup a Queued
  attempt becomes Interrupted and a Running one is adopted once, only from
  its own receipt and output. Nothing is resubmitted automatically.
- **Validation.** Both receipts are checked (schema, ids, hashes, library and
  licence, rate, bones, units and axes, contact interval, events on the
  performance's frames, only the chain changed, model preserved,
  human_approved false) before the GLB is imported through the
  content-addressed model import. A compiler refusal is stored with RAC's own
  reason.
- **Review.** Approve, or reject with a note; both are final, and the
  approved clip and receipt never change. One correction per rejected or
  refused attempt nudges the anchor or the drift tolerance. "Use in
  performance" writes a new scene version and a new performance revision in
  one transaction against the versions read, idempotently.
- **Routes.** `GET /api/motion-library`; `POST .../motion-plan/check`;
  `GET`/`POST /api/scenes/{sceneId}/instances/{instanceId}/motion-candidates`;
  `GET /api/motion-candidates/{id}`; `POST .../decision`; `POST .../use`.
  No MCP or WebMCP tool makes, decides or uses a candidate.
- **UI.** A Motion candidate panel under the Performance panel in the Motion
  inspector, opened on demand (it describes the compiler once per opening;
  doing it on every selection made a P02 tablet race visible).
- **E2E stand-in.** `scripts/e2e-compiler-stub.ps1` now answers both stages
  with P03's fixed numbers; `scripts/run-e2e-server.ps1` configures it.
- Not proven: using a real RAC candidate (the scene refuses its clip: it keys
  the armature node `Rig` and its rest pose drifts by 2.3e-6; RAC's fix comes
  first); a used clip's compiled offset (it plays from frame 0); human review.

## Performance proposals for one actor and range (P05, 2026-12-17)

- A **performance proposal** is a staged change to one actor's performance
  over one frame range, bound to the scene version, the performance revision
  and that revision's payload hash (the state token) it was read at. Table
  `ScenePerformanceProposals` (migration `20261217-performance-proposals-v37`,
  pre-migration backup; v35 and v36 left to other branches), filtered to the
  active project, unique idempotency key per project. States: Pending,
  Applied, Rejected, Stale. Origins: `manual`, `mcp`, `webmcp`.
- `ScenePerformanceProposalService` is the one path for every origin. Staging
  runs the checks a save makes (`ScenePerformanceService.CheckChangeAsync`,
  now shared with `SaveAsync`: clip, scene, locks), then refuses a no-op, any
  lock or unlock, and anything that touches a frame outside the range, named
  ("Rear foot plant (frame 82 → 90)"). A beat touches its old and new frame;
  a contact its whole window when what or where it holds changes, only the
  moved edges when just its window moves; rate, length, span, cast and note
  touch every frame. Staging writes no revision. The server computes the diff
  (change lines, beats/contacts/spans before and after, locks held before and
  after, unchanged outside range) on every read.
- Apply (`POST /api/performance-proposals/{id}/apply`, artist only) writes
  one revision through `ScenePerformanceService.SaveAsync` with the proposal's
  base as the expected revision and key `performance-proposal:{id:N}`; the
  decision commits in the same transaction. Applying again, or after a lost
  answer, returns the revision the key owns. A base that moved on is 409 and
  marks the proposal Stale. Reject writes only the decision; an applied
  proposal is undone in the panel, not rejected. Neither approves, renders,
  dispatches nor ships. Revision origin reads `Proposal (manual|mcp|webmcp)`.
- Routes: `GET /api/webmcp/director/performance-context`,
  `POST /api/webmcp/performance-proposals` (closed schema, origin webmcp),
  `GET`/`POST /api/scenes/{sceneId}/instances/{instanceId}/performance/proposals`
  (list; manual stage of a full payload), apply and reject above. Server MCP:
  `get_performance_context` (read-only) and `propose_performance_change`
  (ReadOnly=false, Destructive=false, Idempotent=false; stages only). No tool
  applies or rejects. A change set names beats and contacts by id (≤16/≤8);
  a contact's model revision is the one the scene holds for the object.
- Browser WebMCP: the same two tools (now 14 registered), bound to the open
  scene, the selected actor and the range in its Performance panel. Refused
  with `no_scene_open`, `wrong_surface`, `unsaved_scene`, `no_actor_selected`,
  `unsaved_performance`, `wrong_target` (another actor) and `stale_context`
  (a revision or token no longer on screen; the server checks again).
- Performance panel: **Propose instead of saving** (From/To frames, **Fit
  range to my changes**, an optional why) and **Proposals** for the selected
  actor (origin, range, why, change lines, before/after, preserved locks,
  unchanged-outside line, Apply as revision N / Reject; Stale shows its reason
  and cannot be applied; Apply waits while the panel has unsaved edits).
  Decided proposals fold under **Decided**. Proposals are server state, so a
  reload, a restart or a page without WebMCP shows the same list.
- Working packages carry proposals (both payloads rewritten to the copy's ids,
  hashes recomputed, `SourcePayloadHash` kept); a package from before P05
  imports with none. Project deletion deletes them. Asset usage does not count
  a proposal as a use.
- Not proven: an actual MCP or WebMCP host (only a JSON-RPC test client and a
  `document.modelContext` shim), human review of the panel, a physical stylus.

## Meta Muse Video 2 on a mocked protocol (V01b, 2026-12-17)

- Muse is a hosted, paid route behind two switches: `Integrations:Meta:MuseVideoEnabled` (saved with generation settings, off by default) and a Meta key in its own Windows DPAPI slot, `<DataRoot>/credentials/meta.dpapi`, managed by `GET`/`PUT`/`DELETE /api/integrations/meta/credential` (trusted-local, writes need `X-Storyboard-Studio: 1`, only a status is returned). Without both, Muse stays planning only and Prepare is refused.
- The endpoint is `https://api.meta.ai/` unless configuration says otherwise; plain `http` is allowed only for loopback, and a non-Meta host needs `AllowCustomEndpoint`. Browser journeys point it at a loopback stand-in on `127.0.0.1:5185`.
- `POST /api/shots/{shotId}/muse-video` freezes a `museVideo` packet (no seed, no H3 tags, no paths; guide, look and cast picture by asset id and SHA-256; a conformed 1280x720 24 fps copy when needed). `GET /api/manifests/{id}/hosted-consent` lists every file, the estimate and the notices; `POST /api/manifests/{id}/hosted-generate` with the manifest hash and consent digest is the only dispatch. The ordinary dispatch route, MCP and WebMCP cannot send a Muse packet.
- Owned jobs record remote file ids, a submission-started mark and the video id before polling; a restart reconnects, and a submission that started without an id fails instead of being sent again. Takes are probed, archived unchanged, imported as a muted editing copy, listed by `GET /api/shots/{shotId}/muse-takes` as not current and not approved, and never promoted.
- Migration `20261217-hosted-video-jobs-v35` adds `HostedVideoApprovals`, `HostedProviderFiles` and `HostedVideoRuns`. Working packages carry Muse jobs as history only.
- Meta's protocol, price and limits are planning assumptions dated 2026-12-17. No live call has been made.

## An actor's performance, saved as revisions (P02, 2026-12-17)

An actor with a clip binding can be given a performance from the scene's Motion inspector: the clip as one span over a frame timeline, named beats, held hand or foot contacts pinned to a prop instance and the model the scene held for it, a cast stored on the performance, and five locks (timing, contact windows, prop anchors, camera, casting). `ScenePerformanceService` owns it: project-scoped `ScenePerformances` (one per scene and actor, pointing at its head) and immutable `ScenePerformanceRevisions` (payload `framewright.performance/1`, SHA-256, parent, restored revision, kind, origin, change lines, scene version, actor model and an idempotency key unique per project), added by migration `20261217-scene-performance-v33` with a backup. Routes: `GET /api/scenes/{id}/performances`, `GET`/`PUT /api/scenes/{id}/instances/{instanceId}/performance` and `POST …/performance/undo`; every write carries the scene version, the performance revision and a key, and a stale one is refused with 409. Undo writes the parent's content as a new revision. A locked value changes only after a revision that unlocks it, and the camera, timing and anchor locks also guard scene saves; an actor whose performance holds a lock cannot be removed. The clip binding is still the only thing that moves the actor: the span must equal it, so playback, capture and blocking are unchanged, and a clip with no performance reads as a read-only projection. Working packages carry both tables (schema 5 unchanged) with remapped IDs, recomputed hashes and the original hash as provenance; a removed actor or prop stays a dangling reference. Not built: playing anything from the performance, more than one span, approvals, a performance revision in shot snapshots, rig fingerprints, viewport picking of the contact point, and WebMCP/Director Mode tools (P05 calls the same service). See the P02 results in `docs/goals/directed-performance.md`.

## Guide export, returned takes and H3 diagnostics (V01a, 2026-12-17)

- **Make this take in another tool** in Generate video exports a shot's guide
  as a folder for a tool Framewright has no connection to. The folder holds:
  the guide take byte for byte, the start frame and cast pictures, plain
  direction with no H3 tags, `timing.csv`, a README and `manifest.json` with
  every file's SHA-256 under a return ID. Routes:
  `POST`/`GET /api/shots/{shotId}/video-guide-exports` and
  `GET /api/video-guide-exports/{returnId}/download`. The zip is rebuilt from
  the frozen record and is byte-identical on every download. A file whose
  library copy changed is refused with 409.
- The take that tool returns is imported against its row:
  `POST /api/shots/{shotId}/video-guide-exports/{returnId}/takes`, multipart,
  with the `X-Storyboard-Studio: 1` header. Size, rate, frames and length come
  from probing the file. The tool and settings are kept as typed and labelled
  unverified. The same bytes are the same attempt. A take is never current or
  approved.
- An export refuses returns (409, the reason shown on its row) once the shot's
  version changed, the take is gone or failed, its video hash changed, or the
  shot pins another take. Export again.
- Migration `20261217-video-guide-exports-v34` adds `VideoGuideExports` and
  `VideoTakeImports`. Working packages carry both. A copy keeps each export's
  return ID.
- Preparing a follow-motion packet accepts `planDigest`, the digest of the H3
  plan the artist reviewed, and the panel always sends it. A different current
  plan is refused with 409. Version 4 packets are unchanged:
  `fixtures/video/hall-010-follow-packet-v4.json` holds HALL-010's packet, and
  a test compares a freshly prepared one against it.
- `GET /api/shots/{shotId}/video-manifests/{manifestId}/h3-diagnostics` reads
  a frozen follow packet offline and returns its checks and the coverage
  sentence: frames read on H3's grid, inputs at their hashes, tags, and the
  local workflow file. It includes the hold that would let H3 read the whole
  guide (four frames for HALL-010), but makes no derivative. The dialog shows
  it after Review. No provider is asked.

## A pinned guide and read-only video destinations (V01, 2026-12-17)

- A shot can pin the blockout take its video follows: **Save choice** in the
  follow panel stores the take's job, video asset, content hash, binding, the
  whole frame range and a destination on the shot (migration
  `20261217-shot-video-choice-v32`, own revision, never the shot's version).
  `GET`/`PUT /api/shots/{shotId}/video-choice`; a stale revision is 409, an
  image-only or unregistered destination, a part of a take or another mode is
  400, a different video than the one reviewed is 409. Working packages carry
  the choice and import remaps its IDs.
- `GET /api/shots/{shotId}/video-plans?expectedShotVersion=&renderJobId=&startCandidateId=&quality=`
  plans every registered destination from one take, from local data only: it
  asks no provider anything and saves nothing. Each plan is Ready, Needs
  decision or Unavailable with a remedy, and says what it sends, what goes as
  words, native size, delivery conversion, lost frames, exposure, cost and
  seed. Destinations are `VideoProfileV1`s from adapters implementing
  `IVideoProfileSource` or registered on their own (`VideoProfiles.cs`): H3
  follow-motion (local, ready), Meta Muse Video 2 (planning only, no adapter,
  figures from the goal dated 2026-12-17) and H3 from stills (image-only,
  refused for follow motion).
- Which take a plan or a prepared packet follows: the one named, else the
  pinned one, else (no pin) the newest. A pinned take that is gone or whose
  video changed is refused, never swapped. Prepare is sent the take on screen
  (`guideRenderJobId`).
- In Generate video, following replaces the engine list with a guide picker
  and destination radios built from the plans. An image-only destination shows
  its remedy and **Explore from a still**, which turns following off. Preflight
  still asks the local ComfyUI read-only questions only on Review, Check again
  and Generate.

## A ComfyUI job resumed while ComfyUI is still starting (2026-12-11)

Job `7241dcc1` (Skychasers - Blockout to Frame) was Running with its ComfyUI
prompt id saved when Framewright restarted ahead of ComfyUI. Both ComfyUI
adapters checked `/queue` before looking at the saved prompt id, so the resumed
job failed with "ComfyUI is not reachable … Nothing was submitted.", and the
manifest recorded `ProviderCallMade = false`. Both statements were false, and
the dock offered a Retry that would have sent the prompt a second time.

**Decision: wait and reconnect, bounded; then an honest unknown outcome.**

- A job holding a prompt id reconnects before any reachability check. Only a
  fresh submission, which has sent nothing yet, can say "nothing was submitted".
- When ComfyUI does not answer at all (still starting, or closed), the job keeps
  asking for `Integrations:ComfyUi:ReconnectWaitSeconds` (default 300). Its
  phase reads `Waiting for ComfyUI to answer`, and a job `Warning` names the
  prompt and says it will not be sent again. The same applies when ComfyUI stops
  answering partway through a render. Once ComfyUI answers, ordinary owned-ID
  recovery runs: a finished prompt is collected from its history, a queued or
  running one is waited for, and one in neither is reported lost after
  `LostPromptGraceSeconds`.
- If ComfyUI never answers, the job fails with the phase
  `Outcome unknown: the provider did not answer` and an error that names the
  prompt id. The prompt id is kept and `ProviderCallMade` stays true.
- Retry of such a job (shot or library image) queues an attempt that carries the
  same prompt id. It asks ComfyUI about that prompt first and collects it if
  ComfyUI still has it. Only ComfyUI's answer that the prompt is gone or failed
  leaves the next Retry to render again, from the same frozen packet.
- Independently of the adapters, a failed shot job that holds a provider id
  always records `ProviderCallMade = true`, whatever stopped it, for example
  ComfyUI images being switched off before the restart.

Why wait rather than fail at once: ComfyUI usually finishes starting after
Framewright, and the prompt may still be queued or finished there; failing on
the first refused connection discarded work that could be collected. Why the
wait is bounded: the generation worker runs one job at a time, so an
open-ended wait for a ComfyUI the artist closed on purpose would hold voice,
music and model jobs behind it. Why Retry reconnects instead of refusing: the
artist's way forward stays one button, and the button cannot pay for a render
ComfyUI still holds.

Evidence: `ComfyUiResumeAfterRestartTests` runs the real application and its
generation worker against a stand-in ComfyUI on a random loopback port, where
"down" is that port with nothing listening. A Running job with a saved prompt
id, restarted with ComfyUI down, waits and then collects its prompt once the
stand-in comes up, with no `POST`. Kept down, it fails as an unknown outcome with
the provider call recorded, and its Retry collects the prompt without a `POST`,
for both shot and library-image jobs. A Retry that finds the prompt gone says
so, and only the next Retry renders, exactly once. A resume stopped by ComfyUI
images being switched off keeps the provider call on record. The video adapter
and a mid-render silence are covered at adapter level. Breaking each of the
eight guards in turn failed its intended tests. The backend suite passed 451 of
451.

Added on 2026-12-22: Follow blockout motion, Cut out and New angle checked
reachability first in the same way, so a resumed job of theirs also stopped with
"Nothing was submitted". They now reconnect first too. Two adapter-level tests
run all three with ComfyUI coming back (collected with no `POST`) and never
answering (unknown outcome, prompt id kept); all six cases failed before the
change.

Not covered yet: Retry after a ComfyUI timeout ("did not return a … within N
minutes") still sends a fresh prompt while the old one may be running; a resume
stopped by the Production setup switch or by generation admission is recorded
as a provider call, but its Retry renders afresh; and a `/view` download that
fails because ComfyUI vanished after the prompt finished is not yet marked as
an unknown outcome.

## Follow blockout motion (2026-12-10), and its Max pass (2026-12-11)

- **Follow the animated blockout take (experimental)** in Generate video
  appears only once Production setup's **Follow blockout motion with ComfyUI
  H3 (experimental)** switch is on (off by default, kept when a caller leaves
  it out, locked by an environment setting). Ticked, the dialog reads
  `GET /api/shots/{shotId}/blockout-motion?startCandidateId=` (since V01, the
  video plans) and says what H3
  would receive: the take (frames, rate, seconds, any 24 fps copy, and how many
  frames H3 actually follows), `<Picture 1>` the start frame, the cast after
  it, and what goes as words only. The end frame, the blockout pair, and the
  fixed-ending confirmation are hidden (the take decides where the shot
  lands), only the follow-motion engine is listed (since V01, the destinations), and a take H3 cannot follow
  says why and leaves Prepare disabled. Unticking restores everything.
- `POST /api/shots/{shotId}/blockout-motion` (`BlockoutMotionService`)
  prepares one frozen video packet and sends nothing. It uses the shot's newest
  finished animated take (M17; since V01 the named or pinned take comes first), refused outside 2-15 s, and a finished start
  draft as `<Picture 1>`; the grey still is refused. The cast is each framed
  figure's character, then what it wears, then the shot's own references; at
  most three people or wardrobe pictures go as pictures, and every other
  authority, with the shot's constraints, goes in the prompt as words, in the
  ordinary video prompt's form. A take at another rate is re-encoded to 24 fps
  by FFmpeg's `fps` filter (frames dropped evenly, bit-exact, silent) as a new
  library video; the take is unchanged. A take is re-encoded once: a later
  packet reuses the copy an earlier one froze, and the content-addressed
  library returns identical bytes as the same asset. Off is 409, a stale shot
  409, Max or a blank brief 400, an FFmpeg failure 503 with nothing saved.
- The manifest freezes `followBlockout`: the engine, the take (job, asset,
  hash, binding, rate, frames), the 24 fps reference video by asset and hash,
  whether it was re-encoded, the frames H3 reads, every picture in tag order by
  asset and hash, and the exact H3 prompt. The take's hash also feeds the seed.
- Dispatch is two-way exclusive: a follow-motion packet goes only to
  `comfyui-h3-blockout-motion`, and that engine takes nothing else (400).
  Preflight says which pictures go and which travel as words, and checks the
  engine and that the take is still the one frozen; a changed take is not
  ready and the provider is not called.
- `ComfyUiBlockoutMotionAdapter` uploads the start draft, the cast in order,
  and the reference video, binds them into `workflows/h3-video-reference.json`
  (`MiniMaxH3ReferenceToVideo`: `ref_images.ref_image_0..3`,
  `ref_videos.ref_video_0` through core `LoadVideo` and `GetVideoComponents`),
  drops unused cast slots, persists the prompt id before polling, and after a
  restart reconnects instead of sending again. The clip imports as a video
  take of the shot.
- Since B10 (after the artist's positive verdict, 2026-12-11) a reviewed
  follow take promotes to Max on the same engine: the client sends
  `adapterId: comfyui-h3-blockout-motion`, and the ordinary H3 engine is
  refused (400). `PrepareVideoPromotionManifestAsync` copies the frozen
  `followBlockout` section unchanged; it skips the saved-endpoint comparison
  for a follow take (the start frame is its frozen `<Picture 1>`). The packet
  froze the take's cast and the shot's references as one list, so the
  endpoint passes `BlockoutMotionService.CastReferenceIdsAsync`, which derives
  the cast again from the take's frozen scene still; the frozen list must equal
  that cast plus the shot's references now, at the versions frozen.
- The node declares `audio_vae` a required input, although it encodes with
  it only for reference audio. The workflow loads
  `minimax_h3_audio_vae_fp32.safetensors` for it, and the take stays silent.
  D5 still gates any audio run.
- The take reaches H3 through `ImageScale` (area, centre crop) at the
  generation's own canvas. Sent at its delivery size (3840 × 1608 in the first
  live runs), H3 reads it at up to 1568 × 656. With the video VAE still
  resident, the text encoder then overflowed a 24 GB card into shared memory
  and stalled.
- The connection test lists the route, its node types and its model files
  once it is on. `workflows/h3-video-reference.json` is on the reviewed list
  in `.gitignore`, and `workflows/library.json` lists it with the
  `reference-to-video` capability, which requires `{{REFERENCE_VIDEO}}` and
  `{{INPUT_IMAGE}}`.
- The live canaries ran on SH-010 and LAB-015 (goal ledger, B09), and the
  artist's verdict on the route without audio is positive. Not done: the run
  with the voice line, which waits on D5. The switch stays off by default and
  labelled experimental.

## See a picture from a new angle (2026-12-10)

- **New angle** in the image inspector (`NewAnglePicture.tsx`) sets a view on
  a small orbit around the subject: eight stops of 45 degrees (buttons on a
  ring, arrow keys, or Turn left/right), tilt (low, level, high, top), and
  zoom (wide, medium, close). The view reads back in the LoRA's own words.
  The artist picks the shot the draft belongs to; the shot whose current frame
  is this picture is preselected and marked. Nothing is sent until
  **Generate new angle on {shot}**. Arrow keys move the choice and the focus
  together, as in any radio group, and the tilt and zoom radios keep a
  16 px size beside their words (WebKit otherwise squeezed them to nothing,
  and the inspector's field styles stretched them over the words).
- The panel says "queued" while the job runs and, when it lands, which shot
  holds the draft. It adds no toast of its own: the job goes to the studio's
  job dock, whose completion toast and the library's arrival notice already
  announce it (a second toast raced them for the one slot).
- `POST /api/shots/{shotId}/new-angle` (`NewAngleService`) prepares a frozen
  packet and sends nothing. Rotate snaps to the nearest 45 degrees within one
  turn; beyond a turn either way, an unknown tilt or zoom, a non-picture, or
  an unknown picture is refused (400), an unknown shot is 404, and a shot
  that changed since the artist saw it is 409, creating nothing. The same
  view of the same picture on the same shot version is the same packet.
- The packet's purpose is `NewAngle`, which only the new-angle engine
  declares, so no draft, final, or video picker lists it, and the general
  prepare route refuses it. The manifest freezes the picture as the only
  composition (asset and hash), the target shot's intent and authorities, and
  `newAngle`: source asset and hash, rotate, tilt, zoom, the plain view, the
  LoRA sentence (`<sks> {azimuth} {elevation} {distance}`), and the LoRA file.
- Review pins on the target shot's current frame are not carried into the
  packet: they place references on that frame, not on another picture.
- Generate goes through the existing preflight (which asks ComfyUI, read-only,
  for the nodes and the LoRA, and names a missing file and its `models/`
  folder) and dispatch. Dispatch refuses a packet whose shot moved on.
- `ComfyUiNewAngleAdapter` (`comfyui-new-angle`, job kind `New angle`) binds
  the picture and the LoRA sentence into `workflows/new-angle.json`: the
  current-frame edit baseline (Qwen-Image-Edit 2511) with
  `LoraLoaderModelOnly` at strength 0.9 and a seed from the manifest hash. It
  persists the prompt id before polling; after a restart mid-job it
  reconnects to that prompt and sends nothing twice (tested with a lease left
  behind as a crash leaves it). The
  result is an unratified draft on the target shot, which becomes its current
  frame; the picture it came from is untouched.
- Settings: `Integrations:ComfyUi:NewAngleEnabled` (off) and
  `NewAngleWorkflowPath`. Production setup has its own switch, kept when a
  caller leaves it out and locked by an environment setting; the connection
  test lists the New angle workflow once it is on. A shot that changed is
  refused with **Reload the shots**, which asks for them again.
- `workflows/new-angle.json` is on the reviewed list in `.gitignore`.
- Not done: downloading the LoRA (consent needed, with its hash checked), the
  live canary, and the artist's judgement of identity and look.

## Cut out a picture (2026-12-10)

- **Cut out** in the image inspector (`CutOutPicture.tsx`) asks
  `GET /api/assets/{assetId}/cutout-readiness` what it can do, then queues one
  job on an explicit click: `POST /api/assets/{assetId}/cutout` (studio header
  required). The answer is `Ready`, `Off`, `NeedsSetup`, `Missing` (with each
  missing file and its `models/` folder), `Unknown` (ComfyUI did not answer),
  or `NotAPicture`. Asking only reads ComfyUI's `/object_info`; nothing is
  uploaded until the click.
- `ImageCutoutService` refuses a model or other non-picture (400), an unknown
  id (404), and anything not `Ready` (409), creating nothing. A second click
  while a cut out of the same picture is queued or running is refused too.
- `ComfyUiCutoutAdapter` (`comfyui-cutout`, purpose `Cutout`, route FastDraft)
  binds the picture into `workflows/cutout.json`, persists the prompt id
  before polling, and reconnects to it after a restart. It refuses a result
  that is not a PNG, has no alpha (colour type 4 or 6, or a `tRNS` chunk), or
  is not the picture's size; nothing reaches Assets then. No engine picker
  lists it, and the general image route refuses it.
- The job runs through `AssetImageGenerationService` (kind `Cut out`): the
  packet freezes the picture by hash as the composition and the parent, and
  the result becomes the current revision of the same stack. The revision's
  prompt is the lineage: "Cut out of v{n} ({hash[..12]}): background removed
  by ComfyUI with birefnet.safetensors." The picture it came from stays in
  the stack, unchanged.
- The panel follows its job: when it finishes, the open stack reloads and
  shows the new revision; when it fails, the panel says why. Import revision
  still takes a PNG that already has transparency.
- Settings: `Integrations:ComfyUi:CutoutEnabled` (off) and
  `CutoutWorkflowPath`. Production setup has its own switch
  (`GenerationSetupChange.ComfyUiCutoutEnabled`; a caller that leaves it out
  keeps the saved value, and an environment variable or launch option locks
  it). Once it is on, the connection test lists the Cut out workflow.
- The image stage draws a checkerboard behind each picture, and the scene's
  image card list labels the revisions of one picture `· v{n}` and
  `· current`.
- `workflows/cutout.json` is on the reviewed list in `.gitignore`.
- Not done: installing the model (consent needed), the live canary, and the
  artist's look at the edges.

## Video from two blockout frames (2026-12-10)

- **Render end to match.** On a scene still, the blocking panel's render block
  offers **Start draft to match**: the blockout drafts of the same shot that
  were rendered from another still of the same scene, newest first, with a
  thumbnail of the chosen one. `GET /api/scene-stills/{bindingId}/render-plan`
  takes `startCandidateId` and lists `startDrafts`; `render-from-blockout`
  takes it in the body. `SceneBlockoutRenderService.PrepareAsync` refuses an
  unknown draft, another shot's draft, a still's own candidate, a draft from
  the same still, and one from another scene, and creates nothing.
- The start draft is a frozen continuity anchor in the manifest
  (`sceneBlockout.continuityAnchor`, with the picture's asset id and hash),
  bound first through `SceneBlockoutContinuity` (category `Continuity`, source
  order -1) ahead of the look and the cast. Every engine words it as
  `SceneBlockoutWording.ContinuityRole`, and the brief gains `EndToMatch` once.
  `GenerationOrchestrator` resolves the anchor by hash at dispatch;
  `GenerationPreflightService` lists it first and blocks a changed picture.
  A packet without an anchor is byte-for-byte B03's.
- **Use blockout pair.** `GET /api/shots/{shotId}/blockout-pairs` lists every
  end draft with its start, newest first, with a motion brief.
  `SceneBlockoutMotion.Brief` writes it from the two stills' frozen B02
  contracts and cameras: subjects crossing the frame (by thirds), coming
  closer or moving away, changing pose, turning, leaving, or entering; the
  camera's truck, boom, push-in, pull-back, pan, tilt, arc, crane, or zoom;
  or a held shot. Generate video shows the pair; **Use blockout pair** fills
  both frames and the brief, unticks the endpoint check, and writes nothing.
- A video take's version carries the shot's current picture as its asset, as
  before; the clip is the job's output asset.
- The real-app check ran against a stand-in ComfyUI whose H3 answer is an
  ffmpeg cross-fade between the two uploaded frames at the workflow's size,
  rate, and length, stamped STAND-IN.
- Not done: the live canary and the artist's judgement.

## Joint-level posing of the person stand-in (2026-12-10)

- A person stand-in keeps its preset as a name (`PlaceholderPose`). A custom
  pose adds a turn at every joint: `ScenePlaceholderSummary.Joints`, stored
  as JSON in the nullable `SceneInstances.PlaceholderJointsJson` (migration
  `20261210-stand-in-joint-pose-v30`, with a pre-migration backup). The pose
  name stays the preset it started from.
- `PersonPose` (service) owns the joint list, each preset's turns, the
  validation, and the stored form:
  - all eleven joints, in `PersonPose.Joints` order;
  - XYZ Euler radians, each between -π and π;
  - rounded to a ten-thousandth.

  Turns equal to the preset's own store nothing, so a preset is always a bare
  name. Joints on any other shape, a missing or unknown joint, or a bad angle
  are refused (400) and leave the scene as it was.
- A working package carries the column with the rest of each scene object.
  A scene still's snapshot carries the joints, so the still keeps the pose it
  was rendered with.
- The blocking contract measures a custom pose from the figure's parts.
  `PersonPose.Extents` turns each part's three.js bounding box through the
  joint tree, as three.js `Box3.setFromObject` does. The figure rests its
  lowest point on the floor and keeps the horizontal centre of the preset it
  started from, as the viewport does.
- The contract tells the pose as the nearest preset plus the limbs that differ
  by more than about six degrees, e.g. "a custom pose close to pointing, with
  the left arm moved". In choosing the nearest preset, the whole body's lean
  counts ten times as much as any one limb (`PersonPose.BodyWeight`,
  `BODY_WEIGHT`). Otherwise a standing figure with an arm overhead read as
  "close to prone". The blocking panel and `get_director_context`
  (`selectedObject.placeholder.customPose`) say the same.
- `fixtures/scene-blocking/projection.json` gains:
  - `poseTurns`: every preset at every joint;
  - eight `customPoses`: joints, bounds at height 1, nearest preset, and
    changed limbs. They include an arm overhead and a twist at the waist.

  `unit/sceneBlocking.test.ts` holds them to three.js and the drawn figure,
  and `SceneBlockingTests` holds `PersonPose` to them.
- In the Scene workspace, a selected person gets **Pose** beside Move,
  Rotate, and Scale:
  - Clicking a limb chooses the joint that turns it.
  - The rotate handle turns that joint of the drawn figure.
  - A handle press never orbits the camera.

  The inspector's **Pose joints** group does the same from the keyboard or a
  touch screen: a joint picker, X/Y/Z turns in degrees, and **Reset to
  <preset>**. Choosing a preset replaces a custom pose. The object list marks
  a custom pose.
- The viewport reuses an unchanged stand-in across edits. Since September the
  reuse test had never matched a stand-in: the server reports a stand-in as
  available, while the viewport marks it as a placeholder. So every edit
  rebuilt every stand-in. Its reuse key is now the shape, size, pose, picture,
  and name (the name sets its colour). A custom pose is re-posed in place:
  - The handle keeps hold of its joint.
  - The figure settles onto the floor only once a drag ends.
- Not done: posing a rigged library character's bones. ArtCraft's FK helpers
  fit that, as a candidate follow-on ported with attribution. Physical stylus
  checks are not recorded.

## Front-end QA fixes (2026-12-10)

A hands-on pass through every workspace, on desktop and at iPad Pro 11
portrait size, found three faults that the journeys had passed over. Each
now has a check that failed before its fix.

- **Tablet workspace bar.** Below 860 px the bar was a four-column grid
  holding eight workspaces, so Scene, Shot, Review, and Sequence wrapped onto
  a row below the screen. A journey's click still landed on the one pixel row
  that showed, so nothing failed. The bar is now one row for every workspace,
  and scrolls sideways only if the screen is too narrow for that.
  `studio.spec.ts` "every workspace in the bar is on screen and answers a
  pointer at its own place" clicks each workspace by pointer at the middle of
  where it is drawn.
- **Scene save refusals.** `.scene-workspace` had rows only for its header
  and layout, so its error sat in a zero-height row under the 3D view. An
  exact-character stand-in saved without a character appeared to do nothing.
  The error now gets its own row, as the model and image workspaces already
  do. `scene-setup.spec.ts` checks that nothing is drawn over the refusal.
- **Render from blockout buttons.** `.primary.compact` and
  `.secondary.compact` outranked the blockout rules, so the long labels stayed
  on one line, spilled over their padding, and the buttons were 36 px tall.
  The rules now outrank them. The blockout journey checks for labels wider
  than their buttons and for buttons under 44 px, with two engines chosen and
  with an older still.

Seen and left as they are (older design choices, not faults in this work):

- Workspaces replaced the address rather than adding a history entry, so the
  browser's Back button left the studio. Changed on 2026-12-22: moving to
  another workspace, shot or reference adds a step, and Back and Forward follow
  it. Whatever was open over the place being left (a drawing, the music window)
  closes with it. `workspace-history.spec.ts` covers it.
- Sounds opens with "No sound list is chosen yet" in the error style before
  any list has been chosen.

## Agents can propose the cast (2026-12-10)

- `propose_scene_blockout` person items take `identityMode`,
  `characterReferenceId`, and `wardrobeReferenceId`. `SceneBlockoutService`
  checks them with `SceneService.ValidatePlaceholder`, the rule a scene save
  uses. It checks the named authorities against this project, as a save does,
  and stores them through `SceneService.CastColumns`, so only non-default
  values are kept. A cast on a box, a card, a library match, or an item with
  no shape is refused rather than dropped. Refusals:
  - `invalid_placeholder` for a bad cast;
  - `cast_not_found` for an authority this project does not hold.

  Either way, nothing is staged.
- Migration `20261210-blockout-plan-cast-v29` adds the three nullable columns
  to `SceneBlockoutItems`. Plans made before it come back uncast. A working
  package carries the columns as it carries the rest of each plan item.
- Build copies the cast to each person it makes. A plan whose cast names an
  authority that has left the project builds nothing, and stays Pending.
- The plan review in the Scene workspace names each planned person's cast in
  the words the object list uses (`describeCast`).
- `get_director_context` adds:
  - a `cast` for each object: who a person is and what it wears, by id and
    name, or whether a card is a plate or replaced; null for a model or a
    plain shape;
  - `castAuthorities`: the project's Character, Wardrobe, and Role
    authorities, up to 40, to cast from.

  `contextVersion` stays 1; both are additions.
- No tool renders or generates. The registration test pins the tool list and
  the widened item schema. Actual-host (H) evidence is still owed; the
  journeys use the WebMCP shim.

## Render from blockout (2026-12-10)

- `POST /api/scene-stills/{bindingId}/render-from-blockout` with
  `{expectedShotVersion, adapterId}` freezes a Draft manifest from one scene
  still (`SceneBlockoutRenderService`). It only prepares; the ordinary
  preflight and dispatch start the engine, and the ordinary import adds the
  result as an unratified working candidate. The engines are the three that
  Regenerate from feedback offers (decision D4): `comfyui-fast-draft`,
  `openai-gpt-image`, and `codex-imagegen`.
- The manifest goes through `StudioRepository.PrepareManifestAsync` with a
  `SceneBlockoutSource`. In that path:
  - The composition is the binding's still, and it is never a current-frame
    edit.
  - The sketch is not an input.
  - The blocking contract is the one `SceneBlockingService` derives from the
    frozen snapshot.
  - The still's cast comes first in source order: each framed person's
    character, then what it wears. The shot's own references follow.
  - Comment pins are not carried.
  - A `sceneBlockout` object freezes the binding, snapshot hash, scene and
    version, still asset, cast, and the chosen engine.

  Every other manifest serialises exactly as before, so existing hashes are
  unchanged. The engine is part of the hash, so a second engine on the same
  still is a second manifest, while identical inputs still give back the
  first.
- The orchestrator refuses to dispatch a blockout manifest to any engine but
  the one it was frozen for, and preflight shows that as a blocking check.
- For a blockout manifest, the orchestrator adds `SceneBlockoutWording`:
  - `Composition` to the prompt, in place of the sketch's "rough blocking
    guide".
  - `IsSceneBlockout` to the adapter context. GPT Image and Codex then label
    image 1 a **3D blocking guide**, not the current visual base, and
    ComfyUI's synthesis contract uses the blockout base rule.
- The engines bind references in the planner's usual order: style, then
  characters, then clothing, within each engine's capacity. "Cast-first" is
  the manifest's source order, which decides the order within a category.
  References past an engine's capacity travel as text with the planner's
  reason.
- `GET /api/scene-stills/{bindingId}/render-plan` reports, without preparing
  anything:
  - each engine's readiness and its reference capacity;
  - which references would go as images and which as text, through the same
    planner and workflow choice as preflight
    (`GenerationPreflightService.PlanCompositionReferencesAsync`);
  - the scene's current version, so a still older than its scene is
    reported.
- In the shot inspector, **What the generator will be told** now ends with an
  engine choice, what the chosen engine would receive, why an unavailable
  engine cannot start, and **Render from blockout with …**. A still older
  than its scene says so, and **Open the scene to render a new still** opens
  that scene: `SceneWorkspace` takes an `initialSceneId`. Rendering never
  mixes the newer scene with the older still.
- The artist's look and judgement (V) and live canaries (L) are still owed;
  see [blockout-to-frame.md](goals/blockout-to-frame.md).

## Blocking contract from a scene still (2026-12-10)

- `GET /api/scene-stills/{bindingId}/blocking` says where each object of a
  scene still sits in the frame and what a render from it is told
  (`SceneBlockingService`). It reads only the binding's frozen snapshot, so a
  later scene edit never reaches an older still, and it starts no job,
  manifest, or candidate. Another project's still is not found.
- `SceneFraming` is the service's copy of the viewport's geometry: the orbit
  camera, three.js's XYZ turns, near-plane cutting, and each pose's measured
  bounds. `fixtures/scene-blocking/projection.json` holds both sides to the
  same numbers: `unit/sceneBlocking.test.ts` checks it against three.js and
  the figure the viewport draws, and `SceneBlockingTests` checks the service
  against it. Change the viewport camera or the figure and both fail until the
  fixture and `SceneFraming` agree again.
- Each object gets its framed centre and size, the frame edges that cut it,
  and "camera" when part of it is behind the lens. A person also gets its
  pose, a Sketch facing from its turn relative to the camera (the viewer's
  left and right), whether the whole figure is in frame, and its cast. A
  prone figure's facing is where its head points. Floors are listed as the
  ground. Objects behind the camera or beside the frame are left out with the
  reason. A library model is framed by its profile bounds; one whose model is
  gone is left out. An object that moves is described at its saved place,
  and the text says to follow the picture where they differ.
- The contract text keeps the Sketch contract's shape, and its identity and
  clothing words come from `BlockingCast.IdentityDirection` and
  `ClothingDirection`, which Sketch now uses too.
  `SketchBlockingContractTests` pins Sketch's text byte for byte. Names come
  from the project's authorities when it is read; B03 freezes them into the
  manifest.
- `GET /api/shots/{shotId}/scene-stills` lists a shot's stills, newest first.
  The shot inspector's Intent tab shows **What the generator will be told**
  for the newest, with a choice when there are several: one line per object,
  what was left out, and the exact words. Render from blockout (above) uses
  it.

## Cast stand-ins (2026-12-10)

- A person stand-in can be cast with the Sketch blocker's vocabulary:
  **Identity** (Unique person, Exact character, or Anonymous), **Character**
  (exact character only), and **Appearance / role**. An image card is either
  kept as the background plate (the default) or marked **Replace**. The
  controls sit under the pose in the scene inspector; the object list and the
  placement note say who a figure is cast as.
- `ScenePlaceholderSummary` gains optional `IdentityMode`,
  `CharacterReferenceId`, `WardrobeReferenceId`, and `CardRole`, each left out
  of JSON when null. Only non-default values are stored
  (`SceneService.CastColumns`): an uncast person and a plate card serialise
  exactly as before, so earlier frozen snapshots are unchanged. Switching a
  figure away from Exact character drops its character.
- `BlockingCast.Validate` is the one identity rule for Sketch blockers and
  scene stand-ins. A scene save also refuses an authority the active project
  does not hold, cast on anything but a person, and a card role on anything but
  a card.
- Schema: `20261210-stand-in-cast-v28` adds four nullable `SceneInstances`
  columns, with a pre-migration backup.
- Casting changes nothing a render does yet. B02 turns it into the blocking
  contract a render from the blockout is told (see above).

## Working packages carry authorities (2026-12-10)

- The export has always written a project's characters, wardrobe, and other
  authorities as `authorities` and `authorityVersions`, but the import read
  `references` and `referenceVersions`. The empty defaults also passed the
  completeness check, so every imported project silently had no authorities
  while its shots, sketches, and cast still named them. The import now reads
  the names the export writes, keeping each authority's id, history, and
  picture (remapped to the new project's copy).
- Regression: `PortableProjectTests.AWorkingPackageCarriesTheProjectsAuthoritiesWithTheirHistoryAndPictures`,
  which failed on the old import with an empty authority list.
- A project imported before this fix has no authorities. Importing its original
  package again brings them.

## Stacked lanes and a stereo mix (2026-11-02)

Laying real sound design on the Effects lane exposed two Sequence defects.

**Overlapping clips covered each other.** A lane drew every clip on one row,
so an ambience bed under spot effects hid them and their labels overprinted.
`timelineLanes.ts` now gives each clip the first row where it clears what is
already drawn there (judged on the drawn width, since short clips are drawn at
least 3% wide), and a lane grows a row only when nothing fits. The timeline
grid gives a stacked lane height in proportion to its rows, with a floor of
46 px plus 18 px a row so a three-row lane still fits at 1024×768; if many rows
ever outgrow the screen, the grid scrolls instead of clipping lanes. Short
rows drop the "Media · volume" line.

**The mix's channels depended on clip order.** FFmpeg's `amix` takes its
layout from its first input, and the mix orders inputs by start frame, so a
mono line that started first folded stereo music and effects to mono. Every
clip is now converted to stereo before mixing, which the WAV export and Export
film share. A mono clip plays centred, 3 dB down in each channel, as it already
did beside a stereo clip. A project whose clips are all mono now gets a stereo
mix with the same measured loudness, which plays about 3 dB quieter than the
old mono file did on a player that copies mono to both speakers. Export film's
loudness normalization measures the new stereo mix at its target.

Evidence: unit tests for the row assignment, including this film's eight
effects; `FilmExportTests.FfmpegMixStaysStereoWhenAMonoLineStartsFirst`
(a mono line at frame 0 measures 3 dB down in both channels and a left-only
effect stays left); a Playwright journey that lays a bed and a spot effect over
it, checks that neither covers the other, and opens each by click on desktop
Chromium and by tap on iPad WebKit. Removing the stereo conversion made the mix
mono and failed the FFmpeg test; drawing every clip on one row failed the
journey on both devices. In the real app the Skychasers film's eight effects sit
on three rows with no overlap (49 px rows at 1440×960, 24 px at 1024×768 with
Music still 46 px and nothing scrolling), and its mix came out unchanged (no
sample differed by more than -97 dBFS). The full browser suite passed (214, with
6 desktop-only skips) and the backend suite 433 of 433.

## Effects lane (2026-11-02)

The Sequence had Dialogue, Voice and Music lanes only, so sound design (wind,
a fire, a silence before a blast) had to be mixed outside the app. The
timeline now has an **Effects** lane (`TimelineTrackKind.Effects`, stored as
the track name like the others, so no schema change). An effect is an
ordinary placed audio clip: it plays in the Sequence, is mixed into the WAV
export and Export film, is never captioned, cannot cite a voice profile, and
never reaches image or video generation. Production export treats a placed
effect cue with no audio like a music cue with no audio, as a blocker.

Evidence: two `FilmExportTests`. One shows the lane, captions and the
production blocker. The other renders a film with real FFmpeg: an effect
placed at frame 24 is silent before 1.0 s and plays from its frame, and the
film has no subtitle stream. Dropping the blocker, captioning effects, or
leaving effects out of the film mix each failed a test. A Playwright journey
adds an effect with real audio through the clip dialog, sees it on its own
lane, reloads, and reopens it, in desktop Chromium and iPad WebKit. In the
real app at 1024×768 the fifth lane squeezed Music to 40 px, so the picture
row now gives way first (at least 64 px) and every audio lane keeps at least
46 px; all four measured 55 px there. The full browser suite passed (212, with
6 desktop-only skips) and the backend suite 432 of 432 on a second run; the
first run, made while the browser suite loaded the machine, had one failure
that was not captured and did not recur.

## Max takes delivered in Rec.709 (2026-11-02)

No real H3 Max take could be approved in a Rec.709 project. ComfyUI's
`SaveVideo` node converts frames to YUV with BT.601 and writes no colour tags,
and approval requires tagged, limited-range BT.709. The Max import checked
size, rate and frame count but not colour, and the API tests' probe accepts
every file, so the refusal appeared only at Approve, after the render.

A Max take for a Rec.709 project that is not already tagged BT.709 is now
converted once on import (`FfmpegVideoDeliveryConverter`): read with the matrix
it was written with (BT.601 limited when untagged), converted to BT.709,
tagged in the stream, and probed against the full delivery contract before it
becomes the shot's production take. The provider's file stays in the asset
store, and a `VideoConvertedForDelivery` audit event names both assets. A take
already tagged BT.709 is left as it is, and a failed conversion fails the job.

Evidence: `MaxDeliveryConformTests` runs a Max promotion through the worker
with real FFmpeg (skipped, not passed, without it). An untagged BT.601 take
becomes tagged BT.709 with its frame count and colour intact and can be
approved. Converting by re-tagging alone shifted the test green from 32,192,64
to 20,169,60 and failed it. The backend suite passed 430 of 430. In an isolated
app against the stand-in ComfyUI writing untagged BT.601, a 1920×1080 Max take
of 48 frames was converted, approved, and matched the provider's colours within
five levels at four sample points.

## Export film (2026-11-02)

Finishing the Skychasers film needed scripts outside the app to cut the takes
together with the mix, fades, loudness and captions. The Sequence now has
**Export film**: a durable `Film` job (`FilmExportService`, run by the worker,
recovered after a restart, retried from its frozen packet) that renders one
H.264/AAC MP4 at the project's delivery size, frame rate and exact frame count.

- Each shot uses its Max production take, else its latest video take, else
  its current image held, else black. The dialog lists which before anything
  is rendered, and the job records it.
- The packet freezes asset ids and content hashes, clip placements and caption
  text; a changed asset fails the render rather than substituting.
- `FfmpegFilmEncoder` covers and centre-crops every shot, conforms the frame
  rate, holds a short take's last frame, applies the shared editorial mix
  (`AudioMasteringService.RenderMixAsync`) with two-pass linear loudness to
  -16 LUFS, optional fades, and a soft English `mov_text` track from the
  Dialogue and Voice clips' text. BT.709 projects are tagged in the stream.
- The result is probed against the delivery contract before it is imported as
  a video asset. Video is rate-capped at 12 Mb/s, which bounds a film to about
  five minutes under the asset store's media limit; longer cuts are refused.

Evidence: nine `FilmExportTests`, including an end-to-end render with real
FFmpeg (exact 120 frames, BT.709, audio and subtitle streams) that is skipped,
not passed, where FFmpeg is absent. Removing the last-frame hold failed both
the argument test and the real render. A Playwright journey covers the dialog
in desktop Chromium and iPad WebKit. In the built app against the stand-in
ComfyUI, a three-shot cut (two stills, one H3 take, score and two dialogue
lines) rendered to exactly 360 frames at 1920×1080, -16.4 LUFS, with both
caption cues. Not covered: effects lane, titles, grading.

A later real-app pass (isolated app, stand-in ComfyUI, five shots covering
every source: still, current H3 take, approved Max take, a take made stale by
a newer still, and no picture) drove the dialog in the app and on iPad-sized
WebKit. The film was exactly 384 frames at 1920×1080 with BT.709, both caption
cues at the right times and -16.3 LUFS. Each shot showed its expected picture,
and the stale take's newer still was used. With the options off, the film had
no subtitle track, no fade in and an unnormalized mix. A double click and two
simultaneous requests each made one job. Killing the app mid-encode left
FFmpeg running on as an orphan, still writing the attempt's file. Each attempt
now writes to its own folder and clears an interrupted attempt's folder, and
the loudness pass is killed on cancel like the encode. The killed render was
reclaimed when its five-minute lease expired (the shared rule for every job
type) and completed. Until then it showed as still rendering.

Follow-ups from that pass:
- Startup recovery for shot, asset-image, audio and film jobs treats a lease
  as abandoned once the Framewright process on this workstation that took it
  has exited (`GenerationJobLeaseService.IsAbandoned`). An unreadable owner, or
  one from another workstation, still waits for the lease. In the isolated app,
  a render killed mid-encode resumed at the next start and finished in seconds.
  Model jobs are unchanged.
- The dialog remembers its options per project in browser storage. Films are
  numbered ("film 3"), so renders in the same minute are told apart.
- The Sequence header fits at every width. The title shortens with an
  ellipsis, the audio policy note hides below 1320 px, and Mix WAV, Voice
  profiles and Music library become icons below 1180 px. Measured in the real
  app at iPad Pro 11 portrait and landscape (WebKit), 1024 px Chromium and a
  390 px phone. Before this, Add audio was off screen at 834 px and 1024 px.
- FFmpeg and FFprobe lookup is shared (`MediaTools`).
- The 12 moderate `npm audit` advisories are one `minimatch` issue reached
  only through ESLint (development tooling). npm's fix downgrades ESLint, so
  it is left as is.

## ComfyUI and H3 live feedback (2026-11-01)

Found while making a short film end to end: an H3 Max render sat at "Rendering
in ComfyUI 62%" for an hour while ComfyUI thrashed a partly offloaded model;
pressing Promote to Max after it failed answered 409; and a missing model file
only ever showed up as a failed job quoting ComfyUI's JSON.

- **Live progress.** ComfyUI image and video jobs now show the node stage and
  sampler step from ComfyUI's websocket, heard under the job's own client id
  (`framewright-{jobId}`), with time left from the median of recent steps.
- **Stall warning.** A running prompt that reports nothing for
  `StallWarningSeconds` (600) carries a job `Warning` (schema v25,
  `20261101-job-warnings-v25`, with a pre-migration backup). The frame, the
  inspector, the shot card and, away from that shot, the dock show it in amber
  with what to do. The job keeps waiting; nothing in ComfyUI is touched.
- **Install check.** Production setup's Test connection and the video
  preflight ask `/object_info` whether each configured workflow's node types and
  loader model files exist, naming a missing file with its `models/` folder. A
  blocked video packet offers Check again instead of a Generate that would fail.
- **Plain rejections.** A `/prompt` refusal names the missing model file and
  folder, or the missing node, leading with the file so the clamped failure dock
  shows it.
- **Promote after a failed Max** retries the same frozen packet (attempt 2, with
  lineage); pressing it while a Max render is underway returns that job.
- A built app dispatches its own copy of the workflow files beside the
  binaries; preflight and the install check now recognise an identical copy as
  the library entry, so "Workflow contract is valid" and workflow names return
  in that layout.
- **Camera-move endpoints.** Create Last Frame can also move the camera across
  the live image: push in, pull back, truck left or right, crane up or down.
  The browser crops delivery-shaped windows at the source resolution and
  uploads them; `POST /api/shots/{id}/video-endpoints/camera-move` adds them as
  working revisions beside the live frame and binds Start and Last Frame in one
  change (audited as `VideoEndpointsCameraMove`). Nothing is generated, the
  live frame is untouched, and the next video brief opens with the matching
  move. This replaces the out-of-app crop script used for the film's lateral
  dolly, the fix for a shot H3 had turned into a push-in.

Evidence, on `feat/video-pipeline-ux` from main `e672d03`: 20 new backend tests
(`ComfyUiLiveFeedbackTests`, `CameraMoveEndpointTests`, one in
`WorkflowLibraryTests`) including a real websocket and `/object_info` against a
loopback stand-in, the v25 old-schema upgrade, the promote-retry API path and
the camera-move endpoint; sabotage of the promotion dispatch, the
status-broadcast filter, the model-file match, the median estimate and the
start-window binding each failed its test. Six window-geometry unit tests and
three Playwright journeys pass in desktop Chromium and iPad WebKit. A real-app
journey ran the built app with an isolated data root against a stand-in ComfyUI
on another port (labelled, ffmpeg-rendered clips; no GPU, no real ComfyUI):
install list with one missing file, blocked then re-checked video preflight, a
stalled Low render warning and recovering, a failed Max retried by pressing
Promote again and passing the 1920×1080/24 fps/48-frame delivery probe, a
one-click draft refused with the plain-language message, and truck-right
endpoints cut from the film's SH-040 frame feeding the video dialog. The full
`scripts/verify.ps1` gate passed. Not run: a live H3 render against the
workstation's ComfyUI (not authorized for this pass), and human review of the
amber states and camera-move stage on a physical tablet.

## Offline reviewed-sequence delivery and audio padding (2026-10-10)

`tools/media/assemble_sequence.py` adds a small offline utility for combining
existing hash-bound PNG frame directories, video frame ranges, stills and recorded
WAV clips. It preserves an independent picture master and exact-length 24-bit PCM
mix, writes an H.264/AAC delivery, checks decoded frames/format/duration and samples
each shot from the actual movie into a contact sheet. Source media, application
projects and artistic approval state are untouched. Production-specific profiles
stay outside this repository; this is not a new Sequence UI or provider route.
See `tools/media/README.md` for the schema, CLI and focused checks.

The existing `AudioMasteringService` now pads its longest input mix to the sequence
length before trimming. A real FFmpeg fixture proved the former early-end defect
and a 60-second padded output; existing offset/trim/volume/limiter policy is retained.

Work was isolated in a normal branch from main `e913ed9`, in an independent clone.
The artist checkout on `feat/blockout-person-card` at `d45d747` stayed unchanged.
A transient execution transport disconnect occurred before cloning and recovered
without setup changes, process termination or job restarts. Nine focused fixture
tests pass with Python 3.12.7/Pillow 10.4.0/FFmpeg 8.0.1. An additional retained
160 x 90 fixture uses the intended 16-shot timing: its final movie decodes to
1,440 frames at 24 fps/60 seconds, with 2,880,000 stereo 48 kHz PCM samples,
AAC audio and all 16 contact-sheet samples.

Repository verification passed source checks (40 frontend tests), production
bundle, release-content audit, locked restore, warning-free Release build,
382 backend tests, script/worker safety contracts and vulnerability inspection.
The first browser launch rejected this run's incorrectly named stop sentinel;
only the environment was corrected. The full isolated browser run then recorded
196 passes, six existing skips and two tablet failures: image-card still review
timed out, and a mocked image-job response was disposed. Both unchanged tests
passed in a fresh targeted retry without source or assertion changes. An initial
npm selector-forwarding failure was corrected by using the local Node/Playwright
CLI. The failed runs and traces remain in this clone's ignored `.tmp` evidence;
this is not a clean single-run full-gate pass or proof of a baseline regression.

This increment is implemented and contract-tested as an offline utility. The
actual production frames, full-HD delivery/playback, Unreal use and human visual
acceptance remain separate checks. These fixtures do not establish a shipped UI
workflow or artistic acceptance.

## Portable package and double-click launcher (2026-09-24)

- `src/Framewright.Launcher` publishes **Framewright Studio.exe**, a trimmed
  single-file WinExe that sits beside `Framewright.exe`. If the studio is
  already live it opens the browser. Otherwise it starts `Framewright.exe`
  hidden through `CreateProcessW`, sends output to the usual logs under
  `%LOCALAPPDATA%\FramewrightVoice\state`, and writes the same `framewright.pid`
  state file `start-installed.ps1` writes. It then waits up to 90 s and opens
  the browser, or shows a dialog with the error log's tail.
  - Only the studio's three log handles are inherited (a
    `PROC_THREAD_ATTRIBUTE_HANDLE_LIST`), so a script that reads the launcher's
    output does not wait on the studio.
  - `--stop` stops only the recorded process, and only while it is still the
    `Framewright.exe` beside the launcher with the recorded start time.
  - Settings: `FRAMEWRIGHT_PORT` or `--port`, `FRAMEWRIGHT_LAUNCHER_NO_BROWSER`
    or `--no-browser`, and `FRAMEWRIGHT_LAUNCHER_NO_DIALOG`.
- The installer's Start Menu **Framewright** shortcut now opens the launcher
  directly, and **Stop Framewright** runs it with `--stop`. The PowerShell
  launcher remains only as **Framewright (with local voice)**, because the
  voice worker still needs it.
- `publish-local.ps1` publishes both executables and writes `version.json`. It
  refuses to package `appsettings.Local.json`, which the Web SDK used to copy
  into every package.
- `package-zip.ps1` wraps a published package into
  `artifacts/framewright-<version>-win-x64.zip`: one `Framewright` folder with
  `READ ME FIRST.txt` and `Stop Framewright.cmd`. It refuses data, settings and
  key files, then extracts the zip elsewhere and runs `smoke-launcher.ps1`
  against the copy. `prepare-release-candidate.ps1` runs it and keeps the zip
  with the candidate evidence.
- Portable data lives in `App_Data` beside the exe, which is the existing
  default data root. Updating means extracting a newer zip over the folder.

## First-run creation and in-app generation setup (2026-09-23)

The MVP release goal ([goals/mvp-release.md](goals/mvp-release.md)) made the
first hour usable without a harness:

- A fresh workstation labels its seeded demo as a **Sample** (migration v20,
  `IsSample`, set only when a new database seeds it; never on upgrade or
  import) and greets the artist with "Start your own project".
- A new project needs only a name, is created from a named format, and opens
  on creation.
- A new shot needs only a description; length is in seconds. Camera and action
  are optional server-side. Outside the sample, a shot with no image shows an
  honest "No image yet" frame, not the demo illustration.
- One-click generate buttons read engine readiness and explain what is missing.
- Production setup leads with generation. The ComfyUI address, a read-only
  connection test and switches for ComfyUI images, ComfyUI video and one-click
  Codex images persist to `generation-settings.json` in the data root through
  `GenerationSettingsStore`. Environment and command-line values still win
  and show as locked, and workstation-only callers may change them. This
  replaces `setup.ps1` for those four settings; workflow paths and
  `AllowRemote` remain configuration.
- The SPA fallback sends `Cache-Control: no-cache`, so an update no longer
  opens on a stale `index.html`.

## Scene setup kit (2026-10-08)

Scenes can now be staged by hand before anything is generated. The inspector
has a stand-in kit (person, box, cylinder, sphere, floor, wall) and an image
card picker. A person stand-in is a jointed figure with nine pose presets; a
card shows one project image, unlit, with transparency kept for cutouts.
Selected objects get move, rotate, and scale handles that edit working state
only, plus snap, Drop to floor, and Focus. Shot setup can look through the shot
camera with the delivery frame outlined; orbiting there moves only the shot
camera. Migrations v22 and v23 add `SceneInstances.PlaceholderPose` and
`SceneInstances.PlaceholderImageAssetId`; package import remaps the card's
image. Non-person, non-card stand-ins serialise without the new fields, so
their frozen snapshots are unchanged. The ideas were borrowed from ArtCraft's
scene tools; no ArtCraft code is used. At the time its licence forbade that
use; it has been MIT OR Apache-2.0 since 2026-10-10 (see
[blockout-to-frame.md](goals/blockout-to-frame.md)).
Evidence, sabotage checks, and limits are in
[the goal ledger](goals/scene-setup-kit.md). Not covered: background removal
and human acceptance of how the figure looks.

An agent's blockout plan can now propose the same posed person and image card
(K06). Migration v24 adds `SceneBlockoutItems.PlaceholderPose` and
`SceneBlockoutItems.PlaceholderImageAssetId`; staging validates through the
scene save's own placeholder rules, a card must cite an Image in the active
project, and package import remaps a planned card's picture. Build is still the
only step that creates anything. Proven with the WebMCP shim, not yet in an
actual host.

A twelfth, read-only WebMCP tool, `search_project_images` (K07), lets an agent
find a card's picture: `GET /api/webmcp/images` returns current, non-archived
Image assets in the active project, paged at twenty or fewer, with id, name,
content hash, width, and height. It shares the model search's filter and
starts no import, placement, plan, or job. Proven with the shim, not yet seen
by an actual host.

## Scene local lighting (2026-09-22)

Saved scenes now support named local lights, lighting colors, exposure, filmic
response and grid visibility through ordinary controls. Their settings survive
restarts, frozen review stills and portable project import/export. Migration v19
preserves legacy defaults; scene save and package import enforce the same limits.
See [SCENE_LIGHTING.md](SCENE_LIGHTING.md) for behavior and validation. The live
tavern exercise uses independently inspectable compiler assets and two neutral
skinned characters; it leaves artistic approval pending. Modeling and texture
changes were delivered in Reference Asset Compiler, not duplicated here.

## Project-wide World settings

Framewright now has a dedicated **World** workspace for universal visual language, world canon, always-preserve rules, and negative/anti-drift rules. These values are project data rather than UI-only preferences. Saving them updates the optimistic-concurrency-protected project contract; every newly prepared still-image, asset-image, and H3 video manifest freezes a labeled `PROJECT WORLD SETTINGS` block before the shot-specific brief. Historical outputs and manifests remain unchanged.

The Skychasers default is intentionally described through visual traits—painterly cel shading, hand-painted textures, graphic shape language, designed animation characters, and cinematic lighting—rather than asking a provider to copy a named copyrighted work. The negative contract explicitly rejects photoreal live-action people and glossy game-engine rendering. The sketch interpreter is style-neutral: it removes literal guide marks while preserving deliberate cel shading and linework required by the World contract.

## Project-wide picture and voice authorities

The project contract owns one delivery width, height, aspect ratio, frame rate, color space, and audio sample rate. Curated Cinema scope, Streaming UHD, and Streaming HD presets are starting points, not hidden provider overrides. Still authorities may be larger, but video endpoints must match the project aspect within tolerance. Low and Medium H3 passes are disposable project-ratio proxies; High and promotion-only Max normalize the endpoints to one shared native canvas and encode on the exact project delivery canvas. A mismatched first or last frame is rejected before dispatch rather than stretched, cropped silently, or allowed to produce a differently shaped shot.

Voice identity follows the same authority pattern as picture identity. A reusable voice profile must cite one approved Character authority and one stored audio sample. The character card exposes that sample for playback; the provider voice ID remains the synthesis identity. Consented clones additionally require a durable consent attestation. Voice, dialogue, and music stay on separate editorial tracks and are never baked into H3 generation.

> Decision-ready product, UX, architecture, operations, and implementation record.
>
> Reconciled against the repository on 2026-08-18. This document distinguishes shipped behavior from external commissioning. Read it before changing trust boundaries or enabling a paid/production adapter.

## 1. Current product status

Framewright is a working local-first production application, not a node-graph UI and not a static prototype. It owns the artist-facing path from reference canon and shot intent—with an optional composition sketch—through candidate review, immutable approval, video handoff, and separate editorial audio.

The local product is production-capable. External render routes have explicit, independent commissioning boundaries:

- The no-network local proof adapter is ready and exercises the complete manifest/job/import/review path.
- The loopback ComfyUI still-image route is commissioned with packaged, validated text, sketch, reference-compose, and current-frame-edit workflows. **Add card → describe → Generate draft in ComfyUI** selects the appropriate workflow role from available context. It freezes exact shot context, submits one job, and returns to durable progress without showing a manifest gate. The immutable packet remains available through the API and audit record; it is not an artist-facing prerequisite.
- The selected graph is never invisible: the generation panel and sketch route show a configuration-driven, model-neutral workflow badge such as **ComfyUI Text Draft · Text to image** or **ComfyUI Image Edit · Sketch guided**. Operators can replace an allowlisted workflow without teaching the artist-facing UI a model name.
- YuE2 is the separate local editorial-audio renderer. Framewright owns immutable composition/ABC revisions and associates every output with its source revision; legacy MiniMax audio remains playable as ordinary audio assets. Music is never baked into video generation. H3 video uses a commissioned project-format workflow with optional first/last anchors and quality promotion.
- OpenAI GPT Image dispatch requires a server-side project API key and an explicit Generate click; there is no second feature gate. Preset speech remains independently disabled by default.
- No adapter may clear or interrupt an existing ComfyUI queue.
- No test makes a paid request or touches the active production render system.
- Every provider launch now has a deterministic server preflight. It names the exact allowlisted workflow, declared capabilities, reference capacity, endpoint support, and delivery contract; a blocked preflight cannot mutate a provider queue.
- Generation jobs persist attempts, heartbeats, provider prompt IDs, and retry lineage. A restart resumes an already-submitted ComfyUI prompt through `/history/{prompt_id}` rather than paying for or queuing it twice, waiting up to `ReconnectWaitSeconds` for a ComfyUI that is still starting. A prompt whose fate stays unknown keeps its id and provider call on record, and its Retry asks ComfyUI about that prompt before rendering anything new.

This is the correct production boundary: product state and contracts can be proven without silently commissioning external infrastructure.

## 2. Product promise and invariants

> The artist decides the shot. Framewright packages, validates, and routes the work without making the artist operate a node graph.

Non-negotiable rules:

- Ratify a still before generating video.
- Keep one named shot slot current; replace its candidate instead of creating uncontrolled variant sprawl.
- Ratified authority and shot versions are append-only evidence.
- Identity, wardrobe, props, architecture, style, and world facts travel as explicit constraints.
- World canon is not the same as the current crop. Off-camera does not mean deleted.
- A last frame is optional and must pass geometry/scale/dimension review. It is not a command to leap.
- Video prompts are visual-only. Dialogue, voices, sound effects, and music live on separate tracks.
- Voice clones require explicit consent metadata and an external provider adapter. The built-in OpenAI speech route supports preset voices only.
- Fast draft first; expensive final only after approval.
- Curated routes are the normal UX. Provider knobs remain protected configuration.

## 3. Repository and production boundary

This standalone Git repository contains application code, tests, scripts, and documentation only. It does not contain or vendor:

- ComfyUI source, custom-node source, models, checkpoints, LoRAs, or embeddings;
- active workflow JSON copied from the production installation;
- OpenAI or Codex credentials;
- Skychasers production media or active render assets;
- queue state belonging to another tool or operator.

ComfyUI is an external service. Its workflows are supplied by an explicit filesystem path at deployment time and stay out of this repository.

## 4. Shipped artist workflow

1. Edit the project contract: project/production name, sequence identity, FPS, and aspect ratio.
2. Create immutable authority records for characters, wardrobe, locations, architecture, props, and style. Opening a card enters a dedicated authority workspace: select any revision without leaving, edit library metadata, create a new immutable revision from text/import/shared image lab, copy an older revision forward as the new live top, or delete an uncited attempt. **Generate new revision** is a revise-this flow: the exact selected revision stays visibly active, its approved image is passed directly to the selected ComfyUI or GPT Image edit workflow, and an optional sketch can be drawn over it to direct composition changes. A text-only authority is labeled honestly and generates from its exact identity and locked constraint unless the artist adds a sketch. Version numbers are monotonically issued and never reused after deletion. Frozen manifests and retained placement records block destructive removal of exact authority evidence.
   Asset and authority revisions also support durable exact-image review pins. **Add note** targets the visible image rather than any letterbox margin; pins can be dragged, keyboard-nudged, reopened, and resolved. Notes stay with that exact image asset in both the authority view and standalone still-image studio. **Regenerate from N notes** carries their text and normalized coordinates into the next revision without altering the source.
3. Create a named shot slot with camera, action, duration, selected authorities, and shot-specific locks. The shot inspector provides guided 35mm/full-frame-equivalent lens starting points, standard shot-size language, camera-movement choices, and optional scene-need guidance. Only the artist's selected camera specification is saved into production context; explanatory recommendations are not canon or hidden prompt text.
4. Generate directly from the shot card, or optionally shape composition with pen pressure, text labels, undo/redo, safe-frame overlays, an image underlay, and the **Blocking Kit**. Blocking objects can be dragged or tapped onto the canvas; poseable people support standard stances, joint editing, facing, build, exact character identity, and independent wardrobe or role authority. Custom joint poses can be named and reused from the current project's durable pose library. The sketch remains revision-checked and locally recoverable, but is never required.
5. Freeze a provider-neutral generation manifest. It cites the exact shot version, optional sketch revision/hash and composition asset hash, authority versions, constraints, purpose, and route.
6. Run a local proof or dispatch an explicitly enabled provider adapter. Durable jobs import outputs into the content-addressed asset store and create an unratified candidate.
7. Edit the shot's authority packet and literal rules directly in the inspector. Attached references can be added or removed. On desktop, grab **Drag pin to frame** and drop it directly on the intended face, prop, wardrobe area, or region; the frame highlights as a live drop target and the resulting instruction cites the normalized location and exact authority version. Tapping the same control retains the keyboard/touch-safe click-to-place path. A reference card lists every spatial note, exact cited version, and normalized location, with a direct resolve action. Reference placements are labeled as such in Review rather than appearing as anonymous feedback. Removing an authority resolves its current-version spatial pins so stale guidance cannot survive invisibly. Rule edits use explicit Save/Reset actions, and editing either contract on a ratified shot preserves the ratified authority while opening a new working sketch version.
8. Place version-bound comment pins and durable drawn markup, in the ordinary workspace or in full-view director mode. Switching candidates swaps the image, comments, and markup together; archived drafts are read-only until promoted, so feedback cannot silently land on the wrong revision. Intent, reference, rule, Codex, and edit-dialog controls are also locked while an archived candidate is displayed, preventing a live contract from being edited under an old image. The inline candidate bar exposes **Compare to latest**, **Promote draft**, and **Delete draft** without requiring a workspace change. **Regenerate from feedback** presents three explicit engines: the selected ComfyUI workflow for the fast local route, Codex ImageGen for a ChatGPT-authenticated MCP handoff, and an optional direct OpenAI API lane. Every lane freezes the current candidate (or temporary markup composite), pinned notes, exact authorities, and constraints; none silently substitutes the original sketch. Codex directing advice has a **Make these changes** action that opens the same reviewable revision surface. Promotion copies an earlier image forward as a new working head without rewriting either historical revision; deletion is limited to non-current, non-ratified attempts. Resolve notes and ratify the exact current candidate.
9. Promote a ratified draft to a precision final. A ratified final with a real image asset can freeze a visual-only video packet.
10. Reorder named shot slots on the sequence timeline. Add dialogue, voice, effects, and music clips as separate durable records.
11. Attach recorded audio or synthesize a saved Voice clip through a protected preset-voice route. Review playback and decoded waveform evidence. Browser decoding is capped at 8 MB per source; larger media keeps streaming playback and uses an explicitly labeled guide waveform rather than consuming unbounded browser memory.
12. Export a production package and, when FFmpeg is available and media exists, a separate 48 kHz/24-bit WAV editorial mix, or render the whole cut as one finished MP4 with **Export film**.

Production packages are assembled into a delete-on-close temporary file rather than a process-wide memory buffer, so real video assets do not multiply application memory use during export.

## 5. UX system

The UI uses five persistent rail workspaces plus a focused authority workspace:

- **Board:** shot wall and authority board, creation paths, status at a glance.
- **Assets:** one searchable media pool for images, music/audio, video takes, 3D models, and authority canon; manual collections, smart views, editable metadata, non-destructive archive, and explicit shot placements; image creation enters the existing sketch/approval route and music enters the existing separate audio workflow. A self-contained GLB imports through its own validated route and opens an isolated model inspection surface with an orbiting camera, geometry and material statistics, and scene-space dimensions measured from the stored bytes; the supported subset and its resource ceilings are recorded in `docs/3D_CONVENTIONS.md`. A model is a reusable library record: it carries a revision stack where each revision keeps its own file, measurements, and materials, plus editable name, tags, notes, provenance, and a non-destructive archive, all of which survive a restart. A revision must be the same kind of asset it revises. Models are not shot placements yet.
- **Authority:** focused image/version stack and inspector entered from Board or Assets; it reuses the same image lab as shots and assets, but opens with the selected immutable revision as the explicit source. The source image is full-strength and always included; drawing is an optional edit layer rather than a blank prerequisite.
- **Shot:** image/sketch canvas, poseable blocking layer, shot inspector, exact authority packet, comments, markup, generation actions.
- **Scene:** small editable scenes of distinct instances, each pinned to an exact model revision or drawn as explicit stand-in geometry (including a posable person that can be cast as a character, and image cards), with an orbit camera and basic key/ambient lighting. Two instances of one model move independently; placement is numeric or by handles on the selected object, and dragging empty space orbits the camera rather than moving anything. A scene saves as one unit against the version it was read at, so a stale save is refused instead of overwriting newer work. An instance whose model is unavailable draws as a placeholder and keeps its identity, and removing an instance never touches the library asset.
- **Model generation:** a reference image can be frozen into a model-generation request and queued as durable owned work that survives leaving the screen. The Reference Asset Compiler does the work behind one typed gateway; a missing capability blocks before submission, an uncommissioned route refuses while still reporting what it could do, an interrupted run is reconciled or rerun out loud, a stale source is labelled rather than rejected, and a duplicate delivery produces no second model. Generated models enter the library through the same validated gate imported ones do.
- **Motion:** a clip is read from a model's own file and bound to a scene object, with that object's own trim, speed, loop, playback position, and root-motion policy, so two characters can share one clip and play it differently. A mismatched skeleton or an impossible trim is refused before anything plays; a new binding to another model's clip also needs that model's exact skeleton fingerprint, not just matching bone names. Root motion reaches the scene exactly once, under the rules the binding was saved with: a binding made before scene motion plays exactly as it was always drawn, and a new one keeps the pelvis height in the pose while Offset moves the object by the clip's ground travel from its trim-in, turned and scaled once by the object. A moving loop keeps the distance it has covered. Only the artist moves an older binding onto scene motion. The viewport and the server share one formula, checked against golden vectors in `fixtures/motion/`; the scene evaluation endpoint holds a clip's end through a longer shot, while a single-object sample still refuses a time past it. A blocking still places a walking character where its clip has taken it. A rigid part turns about a pivot and an axis declared in its own space, so its hinge turns and scales with it, with no skeleton. Playback draws; only a save writes.
- **Rigs:** a model's skeleton, bind data, and skin weights are read from the stored bytes. A rig is called animation-ready only when it matches the one documented humanoid profile and passes every check; a skeleton named anything else is an unknown skeleton, and a static prop simply has no skeleton. A rig can be posed for inspection, which is calculated from the file and stored nowhere.
- **Blockout from a reference:** an agent can read the reference image the artist has selected into a bounded construction plan: roles, library matches, simple stand-in geometry (including a posed person and an image card citing a project picture), approximate scale, motion intent, a camera, and what it could not see. The plan is bound to the exact reference bytes and builds nothing until the artist approves it, which creates a new scene of placeholders and existing models and starts no generation. Each object keeps the role and plan it came from.
- **Scene direction:** notes can be pinned to a point on one object, anchored in that object's own space against the exact model revision they were measured on; re-pinning the object to another revision marks the note stale rather than moving it. A browser agent can read which object is selected and stage a change to that one instance, which the artist applies into working state and then saves. Two identical props are two different objects throughout.
- **Director mode:** a full-view state of the Shot workspace, not a separate screen. The rails, context bar, version rail, inspector, and video endpoint strip step aside so the frame takes the whole workstation at the exact delivery aspect; the tools, candidate review bar, Compare, and Exit stay in reach. Because only the shell restyles, the displayed revision, pins, unsaved markup, and unsaved inspector drafts survive entering and leaving it. Escape leaves full view once any modal on top has had its own press, and leaving the Shot workspace always leaves full view. Browser tools read the same state: `get_director_context` reports the exact revision on screen with a state token, and `observe_current_frame` resolves that revision's picture only while the token still matches, so an agent can never describe one frame while looking at another. Both are read-only and neither opens a panel by itself. A browser agent can also stage a bounded edit proposal against the context it read, naming the pinned notes it targets and the shot rules it preserves; the artist rejects it, or accepts and applies it once into the ordinary revision surface. Applying records a single application, refuses a shot that has moved on, and authorizes no provider - the existing Generate action still does that.
- **Authority library:** a project-local working shelf plus a searchable global vault. Importing creates an immutable, provenance-linked project copy; only local copies are offered to shots. Promoting into the global vault is explicit so experimental assets cannot pollute every project.
- **Review:** version comparison, continuity preflight, feedback disposition, ratification gate.
- **Sequence:** picture slots, playhead, durable dialogue/voice/effects/music lanes, playback, shot reorder, package/mix export.

Production UI rules already enforced:

- Canvas receives the largest area.
- Normal decisions have one primary action.
- Every visible control works or is visibly protected/disabled with a reason.
- Core coarse-pointer targets are at least 44 px.
- Text uses a rem-based scale with an 11 px floor.
- Dialogs use the native modal layer, restore focus, and support keyboard use.
- Wipe and volume controls are real keyboard/pointer sliders.
- Loading, empty, failed, cancelled, conflict, and protected states are first-class.
- Accessibility automation checks serious/critical WCAG 2.2 A/AA findings on desktop and tablet flows. This supplements rather than replaces a real stylus and screen-reader pass.

The historical UI audit and its resolution remain in `docs/UI_REVIEW.md`.

## 6. Architecture and trust boundaries

```mermaid
flowchart LR
    UI["React tablet and desktop UI"] -->|"domain commands only"| API["ASP.NET Core local service"]
    API --> DB["SQLite state and append-only audit"]
    API --> Assets["Content-addressed image, video, audio store"]
    API --> Jobs["Manifest and owned job queue"]
    Jobs --> Proof["No-network local proof"]
    Jobs --> Comfy["External ComfyUI still and H3 adapters"]
    Jobs --> Image["OpenAI GPT Image adapter"]
    API --> Speech["OpenAI preset speech adapter"]
    API --> Mix["Local FFmpeg editorial mix"]
    API --> Codex["Read-only Codex directing and setup advice"]
```

Trust rules:

- The browser is untrusted. It receives no provider key, filesystem path, or arbitrary graph payload.
- The API owns validation, concurrency, approval transitions, manifest construction, audit, job ownership, and imports.
- Provider responses are untrusted until size/container validation and content-addressed import succeed.
- Codex can inspect the curated Framewright read model through a loopback-only MCP server. Its only write tool imports a generated PNG/JPEG as a new unapproved candidate from the Codex `generated_images` directory and is explicitly annotated as a write. It cannot ratify canon, clear queues, or access raw database/provider controls.
- Child Codex processes have `OPENAI_API_KEY` stripped from their environment. Codex auth and Platform API credentials are separate trust domains.
- Remote ComfyUI endpoints require explicit `AllowRemote`. The packaged fast-draft workflow is loopback-only by default; replacement and other workflows remain protected configuration.
- ComfyUI submission joins the shared queue and never invokes global interrupt, clear, reorder, or cancellation operations. Polling and downloads are scoped to the returned prompt ID.
- Tablet APIs require an in-person, short-lived pairing session when LAN mode is enabled.

## 7. Persistence and core domain model

One workspace database may contain multiple explicitly scoped projects. The active project is resolved at the API boundary, and project-owned uniqueness, reads, writes, jobs, references, media, clips, voices, backups, and deletion all retain that scope. `Studio:DataRoot` moves the database, encrypted provider credential, exports, backups, and default content-addressed asset root together; `Studio:AssetRoot` is only an explicit advanced override. Isolated tests set DataRoot alone and therefore cannot spill assets into the artist workspace.

Persisted entities include:

- `ProjectRecord`: editable production/sequence/FPS/aspect contract.
- `ShotRecord`: named current slot with stage, approval, sort order, camera/action, cited authorities, constraints, and current asset.
- `CandidateVersionRecord` and `ShotVersionRecord`: working/superseded candidates and immutable ratified history.
- `ReferenceRecord` and `ReferenceVersionRecord`: current pointer, monotonic last-issued version, and immutable canon versions.
- `SketchDocumentRecord` and `FrameMarkupRecord`: revision-checked sketch/annotation content and hashes.
- `GenerationManifestRecord`, `JobRecord`, and `AuditEventRecord`: frozen inputs, execution state, provenance, and operational evidence.
- `AssetRecord`: project-scoped content hash, kind, MIME type, dimensions/duration, storage path, and creation time.
- `AssetCollectionRecord`: project-scoped manual bin name, color, and sort order; deleting an empty collection never deletes media.
- `AssetPlacementRecord`: unique asset/shot/role attachment for image guides, video takes, and audio cues.
- `CommentRecord`: normalized pin geometry bound to a shot version, optionally citing an exact reference ID and authority version for spatial reference placement.
- `TimelineClipRecord`: separate dialogue/voice/effects/music timing, trim, volume, text, audio asset, and voice profile.
- `VoiceProfileRecord`: preset or consented-clone provider identity, linked Character authority, approved sample asset, and consent attestation, never credentials.

Concurrency tokens prevent stale project, shot, sketch, markup, and timeline edits from overwriting newer work.

## 8. Approval and continuity strategy

The intended progression is:

```text
Sketch -> Draft candidate -> Ratified draft -> Final candidate -> Ratified final -> Video candidate -> Ratified video
```

Current gates:

- open notes on the current version block ratification;
- stale clients cannot approve or edit newer state;
- editing a ratified shot creates a new working version and preserves accepted evidence;
- final promotion requires a ratified draft;
- video preparation requires a ratified final with a real imported image;
- identical frozen inputs resolve to the existing manifest;
- output promotion succeeds only if the shot/version still matches the dispatched manifest;
- video endpoints are selected from ratified revisions attached to the shot, never from loose library assets; the current ratified frame is the default start, the end remains optional, and both endpoints must match the project aspect. H3 normalizes them to the same project-ratio proxy canvas and High/Max encode at the exact project delivery resolution;
- visual prompts exclude generated audio.

Continuity checks are intentionally evidence-labeled. The built-in evaluator checks metadata contracts: authorities, locks, comments, crop-vs-canon language, audio separation, adjacent authority bridges, screen-direction language, and video endpoint strategy. It **does not claim to inspect image pixels**. Identity, hands, prop counts, scars, eyelines, and fine visual matches remain a human review gate until an opt-in vision adapter is separately designed and contracted.

## 9. Integration behavior

### ComfyUI still and video

The application includes separate still and H3 video adapters. A route is dispatchable only when:

- the matching submission flag is true;
- the endpoint is loopback, or remote access has an explicit opt-in;
- an external API-format workflow file exists;
- placeholders required by the route resolve.

The adapter appends its work to the shared queue, reports the real number of running and pending jobs ahead, uploads only manifest-owned inputs, polls only its returned prompt ID, and downloads only that prompt's output. It never clears, interrupts, reorders, cancels, or harvests other work. Control JSON is capped at 5 MB, and provider media is streamed through a bounded delete-on-close file instead of being accumulated in memory: 25 MB for images and 500 MB for video.

While a prompt runs, the adapter listens on ComfyUI's websocket under a client id derived from the Framewright job (`framewright-{jobId}`), so it hears its own prompt's node and sampler-step reports and nothing else, including after a Framewright restart. The phase reads, for example, `Sampling · step 12 of 32 · about 2 min left`; time left comes from the last few steps only. If a running prompt reports nothing for `Integrations:ComfyUi:StallWarningSeconds` (default 600), the job carries a `Warning` (schema v25) that the dock and the frame show in amber with what to do; the job keeps waiting and ComfyUI is not touched. The listener only receives, discards preview frames, reconnects quietly, and can be switched off with `Integrations:ComfyUi:LiveProgress=false`, leaving queue-position progress.

`POST /api/setup/comfyui/test` and the video preflight ask `/object_info/{node}` whether ComfyUI has every node type and loader model file the configured workflow files select (`ComfyUiInstallCheck`). A `/prompt` refusal is translated into the missing file and its `models/` folder or the missing node. Pressing Promote to Max again after a Max attempt failed retries that same frozen packet (append-only, attempt 2 and onward) instead of answering 409; a Max render already underway is returned rather than duplicated.

### OpenAI GPT Image

The precision adapter uses a server-side bearer credential and the Image API edit route. The frozen composition and up to eight approved reference images are multipart image inputs. The response is size-checked, decoded, imported, and bound to its manifest/request ID.

Credential-bearing endpoints default to `api.openai.com` over HTTPS. A different host is rejected before any request unless `AllowCustomEndpoint` is explicitly enabled for a reviewed proxy contract; non-loopback HTTP is always rejected.

### OpenAI preset speech

The speech adapter uses `POST /v1/audio/speech`, defaults to `tts-1-hd`, requests WAV, and attaches the result only to the exact saved voice-clip version. It makes no automatic retry after an uncertain provider response. `tts-1` may be configured when latency matters more than quality. The current official model catalog marks `gpt-4o-mini-tts` deprecated, so it is not the default. Consented clones remain external-provider profiles; Framewright does not invent a custom-voice OpenAI contract that official documentation does not establish.

### Local Qwen character voice

Qwen voice design and consented-clone synthesis use a separate native Windows worker so Dockerized Framewright does not need GPU drivers, the ComfyUI Python environment, or a host filesystem mount. On a new workstation, `scripts/setup-voice-worker.ps1` provisions `%LOCALAPPDATA%\FramewrightVoice`, installs the reviewed exact voice-specific package versions plus SoX 14.4.2 while retaining ComfyUI's CUDA PyTorch base, fetches both model repositories at full commit hashes, records a SHA-256 inventory, and renders a real offline canary WAV. The application package contains this bootstrap and bridge but never the roughly 9 GB of model weights. `scripts/start-voice-worker.ps1` starts the worker hidden only after revalidating the checked-in model lock, every recorded model and canary hash, the exact interpreter, bounded package/runtime hashes, imports, versions, and CUDA availability. It then proves the authenticated health endpoint. Worker token, exact PID identity, and logs live under durable `%LOCALAPPDATA%\FramewrightVoice\state`, outside both source and replaceable install roots. The inference bridge sets Hugging Face and Transformers offline modes and loads only the recorded local model directories. The API accepts only a configured localhost or `host.docker.internal` endpoint, sends the token in a dedicated header, and exposes only bounded health, design, and clone contracts. The worker serializes GPU inference and cannot execute caller-supplied commands or paths. Source/Docker launchers and the installed Start Menu launcher start this boundary automatically; the latter waits for API liveness and opens the browser. If optional voice setup is absent or unhealthy, the application still starts in a visibly degraded mode rather than taking the board offline.

### Codex

Discovery runs the official CLI login status. Assistance uses `codex exec --ephemeral --sandbox read-only` with a bounded shot/setup packet. Advice is not application authority. Unattended ImageGen uses an isolated per-job directory; native runs keep `workspace-write`, while the unprivileged Docker deployment uses the container itself as the outer boundary because its kernel blocks Codex's nested user namespace.

### FFmpeg

When `Studio:Tools:FfmpegPath` resolves, or `ffmpeg` is on `PATH`, the sequence can mix all attached audio clips. The server applies trim, timeline delay, 0-200% volume, `amix`, and a safety limiter into a separate 48 kHz/24-bit WAV. Guide clips without media remain silent and are reported. Music is never inserted into video generation.

Docker installs FFmpeg and FFprobe together. Native/package installs do not
redistribute either binary. For production video, `ffprobe` must be on `PATH`
or `Studio:Tools:FfprobePath` must resolve. Framewright runs a counted-frame
probe before a Max render is bound and again before ratification, comparing the
encoded canvas, frame rate, frame count, and duration with the frozen project
and shot contract. The verified metadata is retained in the ratification audit;
later readiness/export relies on the unchanged content-addressed asset hash
instead of repeatedly scanning every movie during UI readiness polling.

## 10. Authentication and credential reality

Codex sign-in and OpenAI Platform API access are separate:

- Codex uses its official ChatGPT/browser sign-in store. Official Codex ImageGen uses built-in `gpt-image-2`, supports edits and multiple reference images, and counts against general Codex usage limits.
- Framewright does not extract or proxy that OAuth credential. The app prepares an immutable manifest; Codex reads it through MCP, runs built-in ImageGen, and returns the output through an approval-marked candidate-import tool.
- General OpenAI API requests use a server-side Platform project credential.
- Current official OpenAI documentation does not establish a general consumer “Sign in with OpenAI” OAuth flow that a local third-party application may exchange for arbitrary GPT Image or speech API access.

Framewright therefore offers an honest **OpenAI project credential** setup on the loopback workstation only:

- Windows stores the key in a CurrentUser DPAPI envelope under `App_Data/credentials`.
- `OPENAI_API_KEY` remains a read-only fallback for service deployment. Docker passes it only when the operator adds it to the ignored `.env`; an absent key leaves the direct GPT Image lane unavailable without preventing startup.
- The secret is excluded from SQLite, logs, manifests, browser storage, child Codex processes, backups, and production packages.
- Status endpoints return only configured/source/manageability metadata.
- Tablet clients cannot read, set, replace, or delete provider credentials.

Official OpenAI references:

- [API authentication overview](https://developers.openai.com/api/reference/overview)
- [Image generation guide](https://developers.openai.com/api/docs/guides/image-generation)
- [GPT Image 2](https://developers.openai.com/api/docs/models/gpt-image-2)
- [Speech endpoint and TTS models](https://developers.openai.com/api/docs/models/tts-1-hd)
- [Current model catalog](https://developers.openai.com/api/docs/models/all)
- [API key safety](https://help.openai.com/en/articles/5112595-best-practices-for-api-key-safety)

Recheck official docs before changing authentication or model defaults.

## 11. Configuration

Safe defaults in `appsettings.json`:

```json
{
  "Studio": {
    "AllowLan": false,
    "Tools": { "FfmpegPath": "", "FfprobePath": "" }
  },
  "Integrations": {
    "ComfyUi": {
      "Endpoint": "http://127.0.0.1:8188",
      "SubmissionEnabled": false,
      "VideoSubmissionEnabled": false,
      "AllowRemote": false,
      "ExternalWorkflowPath": "workflows/fast-draft.json",
      "ExternalCurrentFrameWorkflowPath": "workflows/current-frame-edit.json",
      "ExternalTextWorkflowPath": "workflows/text-draft.json",
      "ExternalVideoWorkflowPath": ""
    },
    "OpenAI": {
      "SpeechSubmissionEnabled": false,
      "AllowCustomEndpoint": false,
      "ImageModel": "gpt-image-2",
      "SpeechModel": "tts-1-hd"
    }
  }
}
```

Do not commit a local override containing secrets or active production paths.

## 12. Workstation, tablet, backup, and release operations

Development:

```powershell
.\scripts\dev.ps1
```

Full release gate:

```powershell
.\scripts\verify.ps1
```

Self-contained Windows publish and install:

```powershell
.\scripts\publish-local.ps1
.\scripts\smoke-package.ps1
.\scripts\smoke-installer.ps1
.\scripts\install-local.ps1
```

The publisher refuses to include `App_Data`. The package smoke also rejects credentials, project data, ComfyUI models/workflows, and production media before exercising the same managed launcher used by the Start Menu against a disposable data root: optional voice startup, API liveness, and the browser-ready URL. Installation copies and hashes the package into a same-volume sibling stage before activation, moves `App_Data` deliberately, and swaps directories with rollback. The installer smoke injects a failure after activation and proves the previous executable/package and durable project data return byte-for-byte.

Tablet mode is process-scoped. Production use should supply a trusted PFX certificate:

```powershell
.\scripts\create-tablet-certificate.ps1
.\scripts\start-tablet.ps1 -CertificatePath "$env:LOCALAPPDATA\Framewright\certificates\framewright-tablet.pfx"
```

The generated certificate carries hostname, localhost, and current IPv4 SAN entries. Install the exported public CER as trusted on the tablet first. An explicit `-AcknowledgeTrustedPrivateNetwork` escape hatch permits HTTP on a trusted private LAN, but pairing alone does not encrypt traffic.

Backups can be created from the Setup drawer and are also scheduled by Docker every 24 hours with seven verified archives retained. They contain a consistent SQLite copy and content-addressed assets, never the provider credential. Scheduled output is written to a partial path, integrity-checked, and atomically promoted. Restore is deliberately offline: it stages the archive's exact database and asset inventory beside the current data root, preserves excluded operational state such as credentials and retained backups, and performs a same-volume directory swap. The original generation becomes a recoverable pre-restore directory; a failed swap moves it back immediately, so a database from one generation is never exposed with assets from another:

```powershell
.\scripts\restore-backup.ps1 -BackupPath C:\path\backup.zip
```

The restore command refuses to proceed while the configured application port, a native Framewright process for the installed data root, the Docker container mounted to the selected data root, a WAL, or an exclusive SQLite handle indicates a live instance. Stop the instance using that data root first; a restore is never performed under an active writer.

## 13. Verification baseline

The repository release gate performs:

- deterministic `npm ci`;
- high-severity npm audit;
- TypeScript type checking, ESLint, targeted Prettier configuration checks, and the Vite production build;
- .NET restore/build with warnings visible;
- xUnit API, persistence, trust-boundary, pairing, adapter-contract, restart-recovery, workflow-capability, backup, streaming-limit, authority-history, and speech-contract tests;
- NuGet transitive vulnerability inspection;
- Playwright production scenarios in desktop Chromium and iPad-sized WebKit;
- console/page-error checks, overflow assertions, keyboard/pointer interactions, 44 px coarse-target checks, and axe serious/critical WCAG checks.

`publish-local.ps1`, `smoke-package.ps1`, and `smoke-installer.ps1` define the self-contained Windows x64 artifact gate. They must be rerun and recorded in `docs/RELEASE_EVIDENCE.md` against the exact commit and artifact before a release is tagged; this document does not treat a historical or uncommitted local run as current release proof. The installer stages and hashes a complete candidate before the same-volume directory swap, preserves `App_Data` explicitly, stops only an exactly proven owned voice worker, and restores the prior generation if activation fails.

Browser and API tests use isolated temporary databases. Provider contract tests use fake HTTP handlers. They do not touch active production assets, queues, workflows, or paid endpoints.

## 14. Commissioning checklist

External commissioning is the only intentionally unfinished work. It requires user-specific infrastructure and authority:

1. Export a sanitized, application-owned API-format ComfyUI still workflow into a non-production test path.
2. Validate placeholders, nodes, models, image dimensions, and output selection against an isolated/idle test instance.
3. Run the existing fake adapter contracts, then one user-authorized canary with no other queue work.
4. Repeat separately for H3 video. Do not infer final-frame compatibility from dimensions alone.
5. Create a dedicated OpenAI project credential with appropriate spend limits; save it through loopback Setup or the service environment.
6. Enable one paid route at a time and run a user-authorized canary. Preserve `x-request-id`, manifest hash, asset hash, latency, and visible job outcome.
7. Configure FFmpeg and FFprobe explicitly in the installed service if they are not on `PATH`; export and listen to a short mix, then prove a non-24-fps/non-124-frame Max take can be ratified only when its encoded stream matches the project and shot.
8. Install/trust the tablet certificate and verify pairing, session revocation, and provider-credential denial from the tablet.
9. Download a backup, restore it to a separate test data root, and inspect project, approvals, assets, audio, and audit history.

No agent should commission or probe the active Skychasers render environment without fresh explicit authorization.

## 15. Known limitations and next product decisions

- Built-in continuity is deterministic metadata evidence plus human visual review, not vision-model inspection.
- **Export film** renders a review or delivery MP4 of the cut (H.264/AAC at the project format). Grading, transitions other than the overall fade, titles, and other delivery transcodes remain the editing application's job.
- Automated continuity is deterministic contract evidence. It checks project aspect/dimensions, reference capacity, multi-subject prompting, and first/last-frame compatibility, but visual identity and anatomy still require the artist's eyes.
- HTTPS tablet setup requires certificate trust on each tablet; HTTP remains an acknowledged private-LAN fallback, not a secure equivalent.
- Consent records are attestations, not a legal-document management system. Store the primary consent artifact in the organization’s approved records system and reference it accurately.
- External workflow schemas are deployment contracts. Do not build a node editor into the artist surface.

## 16. Instructions for another AI instance

- Work in this primary checkout; do not create a linked worktree.
- Inspect `git status` first and preserve user changes.
- Do not include ComfyUI code, models, workflow files, provider secrets, or production media.
- Do not touch the active ComfyUI queue or Skychasers production assets.
- Keep every live provider mutation behind its current feature flag until a fake contract and explicit canary authorization exist.
- Preserve immutable approvals, authority versions, manifest hashes, content-addressed assets, and audit events.
- Keep audio separate from video generation.
- Update this handoff whenever a shipped-vs-commissioned boundary changes.
- Run `scripts/verify.ps1` before claiming the repository is release-ready.
