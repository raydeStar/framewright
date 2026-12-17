# Directed performance for Framewright

**Proposed goal · 17 December 2026**  
Keep this goal at `docs/goals/directed-performance.md`. Section 7 holds the implementation status and evidence. Preserve the history of earlier goals.

[Skychasers review](#what-the-bridge-jump-exposed) · [HALL-010](#3-one-scene-to-diagnose-all-three-failures) · [P00 checks](#p00-offline-baseline) · [Results](#p00-results-to-fill-in-the-local-checkout) · [Local Codex prompt](#9-first-implementation-handoff)

> **First session · P00 only.** Build and run offline tests in the local checkout. Limit changes to tests, fixtures and this goal’s ledger after placing the file. Preserve production behavior. The rest of the roadmap describes future work. No generation, model or dependency downloads, credential access, external requests, uploads, cross-repository edits, shipping or push.

[Baseline design](#4-the-first-engineering-work) · [Later acting experiment](#how-much-body-motion-should-the-guide-prescribe) · [Integration](#5-integration-contract) · [Tools](#6-where-each-tool-belongs) · [Build order](#7-delivery-sequence-and-acceptance-ledger)

## 1. The outcome

Direct a performance once, then approve three results independently. The animated scene must read without sound or surface detail. The finished shot must preserve the story, actors and timing. The playable animation must feel right when the player changes direction or cancels the action. A strong result in one area cannot compensate for a failure in another.

**The first product change is “Try another model.”** Select the shot, choose **Follow this performance**, see compatible destinations, then approve one take at a time. Reuse the same editable direction, rigged animation, camera, casting, event times and clean guide. Only the selected destination translates them into files and prompt syntax. A comparison creates a sibling take. Switching the model cannot change motion approval, game assets or previous takes.

**A concrete example for the first screen**

> **Hall 010 · Follow this performance · 5 s**  
> Keep the camera still. Close the hand on the handle, react to the knock, release and step back. The door stays closed.  
> **Try Meta Muse Video 2** · Cloud · Estimated $0.80 for one take · 720p  
> Sends a five-second silent guide, one look reference and one cast image plus direction. Keeps the working scene, rig and mix local. The hand contact needs review.  
> **Try local H3** · Uses your configured ComfyUI · Last 13 frames lack direct guidance with the original guide.  
> **Export for another tool** · Save selected media and directions locally. Bring the result back for comparison.

The choices above illustrate a proposed interface with a configured local ComfyUI and a valid 16:9 guide. For offline estimates, the plan uses the [Meta rate card](https://dev.meta.ai/docs/pricing-rate-limits) snapshot dated 17 December 2026 at $0.08 per input second and $0.08 per generated second. Refresh rates with each supported profile. If cost is unknown, show that explicitly. Never submit a second job as a side effect of previewing options.

**First release candidate.** One five-second encounter at a door, one short approach and pivot, and a face insert. Deliver a reviewed two-shot cut with editable sound, a reusable motion set on one real humanoid rig, and a cooked Unreal test showing a clean interaction and a cancel. Use the door as the first end-to-end proof. Pick a second rig only after the first passes.

The initial target is a Windows workstation, a rig compatible with UE5 Manny and a disposable Unreal Engine 5.8 test project, based on the compiler's existing examples. Verify the installed versions before building. Keep Framewright's asset delivery portable. The game runtime owns player input, response, collisions and state transitions.

**What the director does in the application**

1. Open the existing Scene workspace. Select a character and choose **Performance**. Choose a motion from the library or a reference take. A stand-in can define intent while awaiting a compatible rig.
2. Choose **Reach and withdraw**, pick the handle on the prop, set the interruption on the timeline, and lock the camera and the hand contact. Show which parts have approved sources and which need work.
3. Scrub the action in shot, side and front views. Compare takes from the same camera and at the same time. Mark the first bad frame. Change just the approach, pause or recovery.
4. Approve the motion revision. For video, render a reference take, compare the generated take and review the final master. For a game, select reusable clips and see the import, runtime and review evidence. Each branch can proceed while the other is waiting for hardware or human review.

### What the bridge jump exposed

**The production question.** How much of a 3D performance should the finished shot inherit? Reframing an existing stunt calls for fidelity to the performer. Blocking a new stunt with rough rigs calls for the freedom to improve the acting. In feedback on the posted *Skychasers* clip, an animator criticized the body motion. They recommended controlling placement in 3D and describing the action in words, warning that detailed motion control could cost hours for a ten-second shot. Treat that as a hypothesis. Measure the work required for an acceptable take.

**What we saw.** The source for these notes is the creator’s 20.58 s, 24 fps *Skychasers · Borrowed Sky* technical breakdown. Times refer to that edited comparison, with the gray guide on the left and the finished image on the right. Frame numbers below are approximate, zero-based indices into the edit. They have no relationship to the HALL-010 event clock.

| Where to look | What is visible | What to test |
| --- | --- | --- |
| The crossing · 1.9–2.25 s | The runner in white leaves first. The dark-coated runner dips, then rises while the pushing leg still looks bent. The push is difficult to read in both panels. | Does the supporting foot stay planted while the hips load and drive up? Check the side view before changing any prompt. |
| Orbit · 2.7–4.2 s | Pause near 3.2 s, frame 77. Both figures have one knee high, the other leg folded and a hand reaching forward. The shared pose survives the change of style. | Keep the deliberate slow motion. Can a viewer tell who commits first from each silhouette as the camera moves? |
| Landing · 5.1–5.5 s | The lead runner bends into contact and returns to a sprint quickly. The second runner follows. The bodies overlap and the rail briefly obscures the feet. | Check compression, recovery and foot slide from a clear angle. Mark unseen contacts unverified. |
| First rain · 7.5–10.5 s | Remora’s gaze drops before the cut to the glow at her wrist. The timing makes the discovery legible. | Preserve the gaze cue. Compare how much head and shoulder motion is needed to sell it. |
| Taking flight · 14.25 s onward | The bird and camera follow distinct paths as the wings move. | Keep separate control of camera and trajectory. This shot tells us little about a runner’s foot contact. |

The reel credits Three.js for character and camera animation in the crossing, H3 and two keyframes in *First rain*, and Three.js with FFmpeg for the final effects. It does not identify the bridge’s exact generation packet. There is no verified Muse result here. Similar poses in both panels suggest inspecting the source first. Look for a saved job and its inputs before drawing conclusions about the actual workflow. Keep the review edit, social thread and raw media outside Git. P00 runs without them.

**One direction, three judgments**

| Output | Keep fixed | Evaluate independently |
| --- | --- | --- |
| Editable 3D | Camera, path, actor order, support contacts, intentional time changes | Watch the unlit pass at normal speed. If weight or intention reads poorly, revise the source and retain the earlier version. |
| Picture | Chosen motion revision, identity, framing, contact intervals and story cues | Let the director name which gestures may vary. Check the rendered result against the protected beats even when it looks better. |
| Gameplay | Approved skeletal clip, event order, contact semantics and movement owner | Check that the player can interrupt and recover. The camera orbit, cinematic time ramp and extra video frames stay in the film branch. |

**Why the door comes first.** The moving camera, explosion, two actors and time ramp make the bridge a difficult place to isolate a bug. HALL-010 gives us a stationary camera, one hand, one target and a knock marked on the editorial timeline. The guide stays silent. Return to the bridge for the [acting comparison](#how-much-body-motion-should-the-guide-prescribe) after the baseline is trustworthy.

## 2. What the repositories actually contain

The original planning review covered [Framewright @ 802883f6](https://github.com/raydeStar/framewright/tree/802883f62ed5c735fb8f67a37a0cd524c4de0f12) and [Reference Asset Compiler @ 1db6b775](https://github.com/raydeStar/reference-asset-compiler/tree/1db6b775991680ae6bba2a6949f4aead72270de4). The observations below come from source, documentation and two decoded test assets. Recheck them against the local checkout and record any differences in section 7. Workstation settings, unpushed changes, live providers and play sessions were outside this review.

| Existing capability | Consequence for this plan |
| --- | --- |
| [Scene definitions](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Core/StudioContracts.cs) and [scene persistence](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/SceneService.cs) hold a single clip binding or rigid pivot per instance. [The inspector](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/components/ModelInspectionWorkspace.tsx) already works with named clips. | Keep the current simple path. Add a performance revision with ordered actions, targets and editable timing for directed work. |
| [M15-M17](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/docs/goals/director-mode-3d-scenes.md) already cover clips, shot binding, still approval and exact-frame rendering. [Capture](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/components/SceneWorkspace.tsx) samples at start time plus frame index divided by fps. | Extend the scene's sampler and frozen snapshot. A second editor or a replacement renderer is unnecessary for the first test. |
| [B09-B10](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/docs/goals/blockout-to-frame.md) record silent follow-motion evidence and an approved LAB-015 Max take. Voice conditioning is a separate open decision, D5. | Preserve the successful baseline and promotion path. An accepted shot does not establish which conditioning performed best. |
| [RAC animation recipes](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/ANIMATION_WORKFLOW.md) support retargeting workflows, bounded contact corrections, measurements, review and export. [Reuse instructions](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/ANIMATION_REUSE.md) distinguish wheel, checkout and Unreal components. | RAC owns source preparation and native rig data. Framewright requests work, imports verified derivatives, directs instances and records decisions. Verify the locally pinned version before assuming its capabilities. |
| [Selective animation export](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/CompilerGateway.cs) calls `export-animations`. [Ship to game](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/docs/GAME_BUNDLE.md) sends asset files and a `framewright.bundle.v1` manifest. | Selecting embedded clips does not bake a scene's trims, blends, contact edits or game events. Add a separate animation delivery option, keep v1 clients working. |
| [RAC's prior game review](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/AGENT_TASKS.md) records technically measured motion that failed human gameplay review. | Make side-by-side gameplay and a recorded human decision release requirements. Preserve rejections. Don't reopen rejected character work just to populate a test. |

### Where model choice gets lost

The repository already calls for [model independence](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/AGENTS.md). [GenerationAdapters](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/GenerationAdapters.cs) has an adapter interface and support for recovering external jobs. The main gap sits on both sides of that interface.

| Boundary | What the pinned code does | Change for new work |
| --- | --- | --- |
| Choose a take | [Browser helpers](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/blockoutMotion.ts) name one H3 adapter and use its timing rule. [Setup](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/components/SetupDrawer.tsx) manages configured services. | Display a server-computed plan per available profile in the current video controls. An artist may configure or disable each route independently. |
| Freeze | [StudioRepository](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/StudioRepository.cs) builds the follow packet with a particular adapter, tags and seed. | Freeze neutral source inputs first. Compile a distinct immutable execution manifest for the chosen profile. |
| Check and run | [Preflight](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/GenerationPreflightService.cs) and [dispatch](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/GenerationOrchestrator.cs) both match the follow request to one ComfyUI adapter ID. | Reuse one plan validator for new manifests at both boundaries. Preserve the current checks for legacy packets. Never redirect a frozen packet to a different model. |
| Deliver | [ProductionVideoContract](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/ProductionVideoContract.cs) verifies Max with a source canvas derived from H3's 32-pixel grid. | Separate verification of each provider's native output from validation of the delivery master. Preserve old promotion and validation exactly. |

Adding another entry to a dropdown would leave a valid new take blocked by several of these checks. Simply removing the checks would let an image-only engine ignore the performance.

### Five checks with high diagnostic value

| Check | Source observation | First test |
| --- | --- | --- |
| Motion on screen | [ClipSampler](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/ClipSampler.cs) separates root travel. [SceneViewport](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/components/SceneViewport.tsx) plays the source clip through a Three.js mixer without an explicit Hold/Offset branch in that path. [Blocking](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/SceneBlockingService.cs) advances pivot motion but uses saved placement for skeletal clips. | Compare the real displayed joint, instance and sampled blocking position. A moving mesh can look plausible while its scene origin stays behind. Treat the visual effect as unverified until reproduced. |
| Timing at boundaries | [SceneMotionService](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/SceneMotionService.cs) wraps only past the end and refuses late non-loop requests. The viewport uses modulo for loops and holds the final non-loop pose. The STEP lookup in ClipSampler selects the previous value at an exact interior key. | Exercise just before, on and after each key and trim end. Preserve strict API range validation where clients depend on it. Use a separate explicit evaluation policy for scene playback. [glTF requires exact-key values](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html#appendix-c-interpolation). |
| Rig and identity | Clip binding checks target bone names. [SkeletonFingerprint](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/SkeletonFingerprint.cs) exists. Replacing a placeholder clears its placeholder fields, where cast and wardrobe are currently resolved. | Test same-name bones with different bind transforms. Replace a cast person with a rig and compare the character, wardrobe and ordered pictures in the generated packet. |
| H3 model family | The [checked-in reference graph](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/workflows/h3-video-reference.json) uses `minimax_h3_fl2va_pruned_int8_convrot.safetensors` with `MiniMaxH3ReferenceToVideo`. [MiniMax](https://github.com/MiniMax-AI/MiniMax-H3) and [ComfyUI's reference template](https://github.com/Comfy-Org/workflow_templates/blob/main/templates/video_minimax_h3_r2v.json) distinguish Ref2VA for multimodal references. | Inspect the actual resolved workflow and available model identity. Compare the current setup with Ref2VA under identical conditions. The filename alone cannot establish which weights ran locally or why a take felt wrong. |
| H3 tail and random seed | [BlockoutMotion](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/BlockoutMotion.cs) and the [ComfyUI node](https://github.com/Comfy-Org/ComfyUI/blob/a9d0f809a72b3987c2eb14592d2d8911493578fa/comfy_extras/nodes_minimax_h3.py) align to 17k + 5. [StudioRepository](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/StudioRepository.cs) includes the reference video hash and take ID in seed derivation. | A 120-frame reference supplies 107 frames. The last 13 have no direct video guidance. A changed reference also changes the default seed. Test padding and seed control separately. |

## 3. One scene to diagnose all three failures

**HALL-010 · A noise behind the door.** The character means to enter. A knock changes their mind. Use a locked three-quarter shot that shows eyes, fingers, handle and both feet. The door never opens. Record a natural performance with a physical handle as the acting reference. Pick an approved visual target and a licensed reference for locomotion. Compare against the current best output, including rejected attempts and cleanup time.

| Editorial frames at 24 fps | Acting direction | Testable event |
| --- | --- | --- |
| 0-23 | One short approach. Transfer weight before reaching. | No gliding support foot. The right hand is free. |
| 24-47 | Reach and close the right hand. | Grip begins at frame 42, at 1.750 s. Measure in the handle's local frame. |
| 48-59 | Hear the knock. The eyes lead a small change in head and shoulders. | Knock at 48. Grip stays through 59. Keep sound as an editorial cue. |
| 60-83 | Let go, draw the elbow in and take one step back. | Release at 60. Rear foot lands at 82. No handle turn. |
| 84-119 | Let the shoulders settle. The gaze stays on the door. | End on an intentional hold. Inspect the last 13 frames explicitly. |

For film, the knock happens at 2.000 s in the cut. For gameplay, the same motion has a hold state that waits for input or a cue. A runtime interruption can happen at another time. Keep the same *meaning* of grip, release and retreat without forcing the player's entire action into five seconds.

**Two more tests prevent overfitting.** In TURN-020, walk, stop on either foot, reverse 180 degrees and resume. Compare the same path in 3D, in a medium tracking shot and under controller input at different speeds. In LOOK-030, cut closer during the pause. The near hand stays on the correct side, gaze and screen direction match, and the expression reads without audio. Test the head and gaze layer over idle and walking in game. If the rig has no face controls, mark face evidence unavailable and keep that gate open.

### Reusable directing template · Reach, pause and withdraw

A motion template is a short editable performance with a few named decisions. The same reach can become a reluctant grip on a suitcase, an interrupted switch press or a pause at a door. Preserve the target type and select a new compatible motion if the wrist orientation or support foot must change.

| Field shown to the artist | First example | What survives a revision |
| --- | --- | --- |
| Starting state | Standing still, weight left, right hand free | Named entry pose, facing and available hand |
| Approach | One short step to a comfortable reach | Start and end markers and the planted leg |
| Target | Handle on the closed door | Prop revision and palm transform in handle space, with grip shape |
| Interruption | A knock while the hand is closed | Film cue at 2 s or game event while holding |
| Exit | Let go, step back, keep looking | Exit pose, release event and target facing |
| Performance note | Confidence turns into doubt | Acting objective. Vary anticipation, breath and recovery around the fixed events. |

**How to make the source on a home setup**

1. Stage a real handle at the intended height and distance. With consent, record a neutral take and two different reactions from a stationary camera. Keep shoes, hand and prop in view. Leave room before and after the action. Reference footage alone is useful even without a tracking model.
2. Pick the take whose weight and intention read best at full speed. Mark support feet, first contact, grip, surprise, release and recovery. Compare the real timing against the sheet. Revise the sheet deliberately if the acting improves. Avoid squeezing a long take into five seconds with a uniform speed change.
3. Use a cleared mocap file, a compatible library clip, or block the key poses from the recording. Keep the raw take. Verify ground height, actor scale, neutral pose, handedness and root direction before cleanup. Scrub the unmodified retarget beside the source.
4. Repair the weight transfer and planted feet first. Then lock the palm, pose fingers around the prop, recover the elbow arc and time the eyes. Filter only noisy intervals. Compare each pass to the raw take so cleanup does not flatten the reaction.
5. For film, bake the approved timing. For a game, keep separate entry, stable hold, interruption and exit segments. Include a neutral cancel from each viable phase. An animator can reuse the same template with a different actor after calibration and contact review.

### Machine-readable test vector

This proposed fixture uses half-open intervals. Use it to construct tests. Framewright, RAC and ComfyUI cannot import it directly. Replace logical roles with exact IDs only inside the active project. Keep workstation media out of the repository.

**Separate the test envelope from the brief.** The JSON below packages the case and two sets of test expectations for convenience. Construct the neutral input from the case, rate, frames, beats, events, contacts, locked and flexible fields plus plain-language direction and the pinned source selection. Keep `profileExpectations` and `replayProbe` in the test harness. Changing a price, destination or replay rate must leave the frozen creative input unchanged. Assert this on the serialized input as well as its digest. The profile examples apply to this one five-second case.

```json
{
  "schema": "framewright.performance-test.v1",
  "case": "HALL-010",
  "rate": { "numerator": 24, "denominator": 1 },
  "frames": [0, 120],
  "beats": [
    { "id": "approach", "frames": [0, 24] },
    { "id": "reach", "frames": [24, 48] },
    { "id": "listen", "frames": [48, 60] },
    { "id": "withdraw", "frames": [60, 84] },
    { "id": "settle", "frames": [84, 120] }
  ],
  "events": [
    { "name": "grip", "frame": 42 },
    { "name": "knock", "frame": 48 },
    { "name": "release", "frame": 60 },
    { "name": "rearFootPlant", "frame": 82 }
  ],
  "contacts": [
    { "from": "actor.rightPalm", "to": "door.handle", "frames": [42, 60] }
  ],
  "locked": ["shot.camera", "actor.identity", "actor.wardrobe", "door.closed"],
  "flexible": ["elbowArc", "blink", "headTilt", "breathing"],
  "profileExpectations": {
    "museVideo2": {"width": 1280, "height": 720, "fps": 24, "duration": 5, "estimatedUsdCents": 80},
    "imageOnly": {"followMotion": "unavailable"},
    "h3": {
      "canonicalFrames": 120,
      "rawRead": 107,
      "heldTailFrames": 4,
      "paddedRead": 124,
      "deliveryFrames": 120
    }
  },
  "replayProbe": {
    "sampleRateHz": 60,
    "eventSamples": [105, 120, 150, 205],
    "interruptions": ["beforeGrip", "duringGrip", "afterRelease"]
  }
}
```

Use source event time for cross-rate checks. At 30 Hz, a 1.75 s event is between two samples. Fire it on the first crossing, exactly once. A paused scrub must never trigger a gameplay effect.

## 4. The first engineering work

Run the three baselines together. Each has a small offline check and separate real-world evidence. Start with existing files and saved takes. A missing provider leaves its own live result open while the other checks proceed.

### Preview · prove one character moves the same way everywhere

Use `fixtures/glb/rigged-figure.glb` and `fixtures/glb/clip-arm-raise.glb`. Both contain the same 17 joint definitions. The clip file's **Step forward** translation values at 0, 1 and 2 s are approximately 0, 0.30 and 0.60 m along +Z relative to rest. These samples were decoded during planning. [Existing API assertions](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/tests/StoryboardStudio.Api.Tests/SceneMotionApiTests.cs) already give the server expectations.

- Place Hold and Offset instances side by side. With identity rotation and unit scale, Hold leaves the object fixed. Offset moves the object 0.30 m at 1 s and 0.60 m at 2 s. Both roots stay at rest relative to their own object. Capture world-space foot, hand and pelvis plus the object transform. A single track is insufficient.
- Compare the browser, `motion-sample` API, blocking description and camera capture at the same scene time. Repeat after reopening and seeking backwards. Test a rotated and uniformly scaled instance, a nonzero trim, an exact loop seam, a STEP key and a shortened clip inside a longer shot.
- Define the transform explicitly. For new bindings derive local travel relative to trim-in, compose scale and orientation into the scene once, and choose either an in-place clip or an advancing track. Keep non-travel pelvis motion. Specify how a moving loop accumulates distance or reject it until supported. Preserve legacy saved behavior by version. No automatic re-interpretation of approved takes.
- Use shared golden vectors for C# and TypeScript. An ordinary viewport playing offline must not need a network call per frame. Preserve the existing strict range error for raw out-of-range API queries. Add a scene evaluation path with explicit hold, loop and gap semantics.

### Video · prove the shot can move between providers

Start with two real specifications and one deliberate negative case. **Local H3** follows a rendered reference. **Meta Muse Video 2** edits that reference. **An image-only test adapter** cannot receive motion. Dry-run all three offline before spending money. Keep generation off by default. No content leaves the computer for planning.

1. Pin the reviewed render job, asset, binding version and frame range. Use a silent, clean view without labels, guides or burn-in. Keep one unmodified master and one appearance still. Assemble an ordered cast set. At the start, use an existing approved render until the new performance editor is ready.
2. Select **Follow this performance**. Both video profiles should offer a plan for the same source hash. A provider accepting only images must explain the gap. Offer a separate **Explore from a still** action with a separate brief if the user wants it. Never market that result as a follow-motion take.
3. Switch profiles before generation. Verify that only the destination plan, derivative files, translated directions and estimate change. Show native size, delivery conversion, exposure of media to a remote service, unsupported controls and any lost frames. Reopening the shot restores the choice. Nothing queues yet.
4. With separate approval for each live test, use one attempt per supported profile. Match the same source content and creative controls. Compare the reference and both results synchronized at 42, 48, 60, 82 and 119. Judge visible grip, weight, reaction, likeness, framing and the ending blind to provider. Repeat only useful comparisons within budget. A single take cannot rank the models.
5. Return to the saved shot and choose **Try another model**. The old result, local sources, game output and approvals must remain unchanged. A disabled service should leave prior results playable and the export path available.

#### How much body motion should the guide prescribe?

**Later picture experiment, outside P00.** An approved performance may need a faithful restyle. A rough rehearsal may need new acting between marks. Record the director’s choice in plain language, independently of the provider. A change of model must never silently change that choice.

In the reviewed [H3 prompt builder](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/BlockoutMotion.cs), “take only its motion and staging” distinguishes movement from appearance. It leaves the degree of pose fidelity open. Check the saved packet before attributing a particular performance to that wording. Retain the legacy path for existing takes.

Once authorized for a live comparison, start within one video profile. Use a single reviewed source. Resolve model identity and guide duration first. This extends the pose-detail test in V3 below.

| Take | Prompt | Guide | Question |
| --- | --- | --- | --- |
| A · Baseline | Preserve the current compiled instruction verbatim. | Original clean guide with the chosen duration treatment. | What does the existing route produce? |
| B · Acting direction | Replace only the motion instruction with explicit locks and freedom. Retain cast, look and audio instructions. | Identical bytes to A. | Does changing the words improve weight and individuality while preserving events? |
| C · Less pose detail | Same text as B. | Make one derivative from the same revision. Simplify only free arm, shoulder and torso motion between marks. Preserve the camera, path, timing and contact poses. | Does the detailed guide still constrain the acting? |

Compare A with B, then B with C. Comparing A with C confounds two changes. Keep model, workflow, rate, resolution, duration, cast and settings fixed. Pair seeds only where supported. Save distinct execution records and the original guide hash. For a model comparison, hold the treatment fixed and change only the destination. Record unavoidable conversions. A private side-by-side edit is never a clean model input.

**Example direction for the bridge, B and C**

> Keep the camera orbit, blast, two paths, takeoff and landing marks, and the slow passage through the air. Remora commits first, drives through the planted leg and reaches for the landing. The runner in the dark coat leaves a beat later, tucks tighter and opens an arm to recover balance. Give each runner a distinct silhouette. Let the hips and knees absorb the landing before each returns to a sprint. Preserve the timing of the reference. Let the shoulders, arms, hair and coat respond naturally between those marks.

**The equivalent direction for HALL-010**

> Keep the camera still and the door closed. The right hand closes at 1.75 seconds and stays on the handle. At the knock two seconds in, the eyes react first. The shoulders tense as the character stops leaning forward. Release at 2.5 seconds, take one step back and plant the rear foot at frame 82. Allow a natural elbow arc, breath and settling motion. Hold the final look.

Judge each take blind at normal speed, then step through the contacts. Record the first broken lock, perceived weight, distinctness of the actors, cleanup time and usable seconds. If the guide already fails in 3D, revise the underlying performance separately. A cleared motion-capture take is a useful additional source for that review. Give it its own revision and verify retargeting and contacts before using it in a new comparison. A convincing film take can still leave the skeletal revision unfit for play. Never write generated motion back into the rig automatically.

#### What happens when the next model arrives

| Artist's need | If the model supports it | If it does not |
| --- | --- | --- |
| Preserve a 3D performance | Map a guide to a documented reference or edit input. State whether motion is guidance or deterministic. | Disable that action. Offer still exploration separately or use a native render. |
| Keep an exact hand contact or lens | Use a verified deterministic 3D render or protected composite for strict frame fidelity. | Generative takes can be auditioned with human checks. They cannot promise a hard constraint. |
| Change the look | Send a look image in addition to motion when supported. List who and what each image represents. | Report every omitted role. Block missing required references. Only offer a user-approved relaxation as a new revision. |
| Use a short insert | Select a documented length. Offer explicit context handles and a cut map if they fit the material. | Block or pick another route if a clean trim is impossible. Do not change the approved duration or stretch the acting. |
| Try an unintegrated tool | **Export guide** creates a minimal folder with silent video, selected stills, plain-language direction, timing sheet, hashes and return ID. **Import take** probes the result and binds it to that revision. | Record outside origin and unverified settings honestly. No automatic uploads, embedded secrets, third-party browser automation or production approval by import. |

#### Meta Muse Video 2 · first hosted adapter

Use the [Meta API guide](https://dev.meta.ai/docs/muse-video), [release examples](https://dev.meta.ai/resources/blog/build-with-muse-image-2-and-muse-video-2) and [published prices](https://dev.meta.ai/docs/pricing-rate-limits). These planning assumptions are dated 17 December 2026. Revalidate them against the intended account and API before enabling the route in a later milestone.

- Use `reference_videos` for this edit. Reserve `previous_video` for a new continuation shot. For a five-second 16:9 scene, send a 1280 × 720, 24 fps MP4 with baked orientation and no rotation tags. Validate container, decoded rate, frame count, shape and timestamps before upload. Muse also accepts MOV and five other output shapes. Each video input must be at least four seconds and all video inputs together at most 30 s. Output duration is 4–30 whole seconds at 720p. Framewright's capture limit can be lower.
- Support one silent guide and two images in the pilot. The API allows up to 20 image, 5 video and 5 audio references. Adopt more only when the user can see the roles and approve them. No voice or soundtrack upload by default. The generated H.264 MP4 includes AAC. Archive it unchanged, then mute or separate the returned audio on the editing copy. The original mix remains authoritative.
- The example below illustrates the **compiled** JSON with fictional IDs. The artist edits plain words. A server adapter turns roles into numbered tags in stable order. Validate the tags after every change. Never reuse a remote file ID for a different project or account. Do not send a seed, H3 tags, a local path or multipart video job body. Meta does not document a selectable seed in this interface.

```json
{
  "model": "muse-video-2.0",
  "duration": 5,
  "ratio": "16:9",
  "resolution": "720p",
  "reference_videos": [{"file_id": "file-example-guide"}],
  "reference_images": [{"file_id": "file-example-look"}, {"file_id": "file-example-cast"}],
  "prompt": "Restyle @Video1 with the lighting of @Image1 and the actor and wardrobe of @Image2. Keep the camera and timing of @Video1. The right hand closes on the handle, pauses at the knock two seconds in, then lets go. One step back. Keep the door closed. Hold the final look. One continuous shot."
}
```

- The estimate for one 5 s guide and one 5 s output is **$0.80**. Three independent such attempts would cost **$2.40** at the quoted rates. Recompute if the user includes handles, extra clips or a continuation. Do not charge the budget for a purely local plan. Store estimate and actual usage separately.
- Wire the job via JSON `POST /v1/videos`. Persist the returned ID, then poll `GET /v1/videos/{id}` every 10–20 s with rate-limit handling. Display the status directly. Progress can stay at zero until it finishes. Fetch `GET /v1/videos/{id}/content` on completion and validate locally. Do not rely on remote history. Meta says results expire after 30 days and this route is outside zero data retention. Clarify storage of separately uploaded files in the consent view.
- Separate provider credentials on the server. [The current store](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/ProviderCredentialStore.cs) is OpenAI-specific and uses Windows per-user protection. Keep its current entries intact. Never put a key into a project, proposal, log or browser response. For app users, include a stable opaque end-user identifier per Meta guidance. Gate file upload and job creation together behind **Generate**. No silent cloud fallback, credential reuse or retry of ambiguous submissions.

#### MiniMax H3 · experiments local to its adapter

Use a single frozen short shot. Inspect offline first. Hash the effective graph, checkpoint and ordered media. Record model family, node revision, sampler, steps, resolution, seed, prompt, dimensions and the number of actual decoded frames. Preserve the existing H3 route and its earlier evidence.

| Experiment | Change only | Decision |
| --- | --- | --- |
| V1. Checkpoint | Compare the current installed family to `minimax_h3_ref2va_pruned_int8_convrot.safetensors` with equivalent settings. Use a 124-frame, 24 fps diagnostic so the whole reference is read. | Verify the loaded file identity and node compatibility first. If already on Ref2VA, skip the redundant arm. If a family is invalid for the route, record that and skip its live run. Never change text or first/last-frame workflows as a side effect. |
| V2. Endpoint coverage | At 120 requested frames, compare the untouched 120-frame source with a derivative holding its last image for four extra frames. Keep the same 120 output frames. | The comparison should expose 107 vs 124 reference frames to H3. Test a visible final action at frame 114 on a separate diagnostic copy. Check for time drift or a frozen tail. Retain the raw reference if the treatment loses quality. |
| V3. Pose detail | Use B vs C from the [acting comparison](#how-much-body-motion-should-the-guide-prescribe). Protect the grip interval and event boundaries. Keep camera, timing, cast, prompt and seed fixed. | Score naturalness, contact, likeness and camera drift blind. Reject a smoother take if the handle slips or the actor changes. The [CozyClay demonstration](https://cozyclay.org/studio/) used Seedance. H3 needs its own evidence. |

**Experiment controls.** Start with one pair per question. Repeat a promising difference on two fresh paired seeds before adopting it. Record GPU time, failures, retakes and minutes of cleanup per accepted second. Set a cost/time cap before each live batch and stop on a stall or an invalid packet. No automated live jobs are part of this plan.

An ordinary Framewright seed includes the reference hash. Implement a bounded comparison mode with one server-issued seed per pair and distinct immutable manifest hashes. Preserve the default seed computation everywhere else. A fixed seed reduces one source of variation. Repeated runs can still differ.

**H3 timing.** Start with 24 fps. For other rates map project time to the guide and generated video clocks separately, then conform to the original length and recheck event times. Changing a container's fps tag cannot correct motion timing. The scene renderer currently caps takes at 240 frames, so 10 s at 24 fps is the scene limit even though the reference check accepts up to 15 s. Keep separate shots for longer scenes. Keep the guide silent and mix sound separately.

### Game · isolate the animation from its controller

Start with one already-approved test rig and one locomotion clip. Prefer the existing Character02 reference **only if** that rig and its input evidence are available. Otherwise use a cleared, compatible test character. The compiler repository does not ship personal assets. Confirm the actual target skeleton, locomotion owner, target hardware and existing animations before exporting anything.

1. Compare the source clip in native authoring, the reopened export, an isolated Unreal sequence and the playable controller. First inspect at 1×. Save the first frame where the four diverge.
2. In an isolated project, run start, stop on each foot, 90/180-degree turns, trigger, cancel, retreat and resume. Check both interrupted and uninterrupted contact. Verify 30 and 60 Hz in-game. Use 120 Hz offline to expose velocity spikes, then test 120 Hz in-game if it is a target.
3. If the sequence is correct but play is wrong, inspect capsule movement, root extraction, blend windows, sync markers, ground contacts and event dispatch before reauthoring the source. Require a cooked build and a hands-on verdict before release.
4. Save timings, event traces, foot and palm tracks, controller speed, camera view and exact build. Keep release assets untouched. A corrected test take stays pending until selected.

## 5. Integration contract

The shared item is an **editable performance with frozen revisions**. The neutral plan describes intent, sources, timing and contacts. The compiler supplies rig-specific animation. The video provider produces a picture take. Game output derives from the approved skeletal source, never from reverse-engineering the final video.

```mermaid
flowchart TD
    Artist["Scene controls or Director Mode proposal"] --> Plan["Performance revision"]
    Library["Cleared clips or mocap"] --> RAC["Reference Asset Compiler"]
    Plan --> RAC
    RAC --> Candidate["Rigged clip and measured evidence"]
    Candidate --> Check{"Motion review"}
    Check -->|Revise a beat| Plan
    Check -->|Select| Motion["Frozen motion revision"]
    Motion --> Preview["Shot camera and guide"]
    Preview --> Select{"Choose a destination"}
    Select --> Local["Local model"]
    Select --> Cloud["Hosted model"]
    Select --> Manual["Export and return"]
    Motion --> Game["Game clips and timed events"]
    Game --> UE["Unreal controller and cooked test"]
    Motion --> Exact["Optional Sequencer render"]
    Exact --> Film["Picture review and sound mix"]
    Local --> Film
    Cloud --> Film
    Manual --> Film
```

### Adding a provider without changing a shot

Implement this in the current services behind one versioned extension to [StudioContracts](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Core/StudioContracts.cs). The names below are proposals. No parallel job system or general plugin marketplace is needed.

| Proposed object | Contents | Rule |
| --- | --- | --- |
| `VideoIntentV1` | Existing project, shot revision, selected render and hash, rational time base, range, camera, performance and ordered role IDs, appearance, required controls, protected events, permitted acting variation, creative direction and editorial audio policy | No model-specific tags, supported dimensions, secrets, remote IDs or seed. The same intent hash may produce many takes. |
| `VideoProfileV1` | Adapter and model version, modes, supported input roles, limits, frame grid, output formats, seed support, locality, pricing date, retention notice and readiness checks | Capabilities belong to a particular route and version. A provider may have several models. An installed model may still be incompatible with the shot. |
| `VideoPlanV1` | Intent hash, selected profile digest, bound source hashes, transformations, explicit omissions, time and crop map, required approvals, cost and warnings | Pure planning with local data. Return Ready, Needs decision or Unavailable with a direct remedy. Keep advisory generated motion distinct from frame-exact output. |
| `VideoExecutionV1` | Frozen plan, derivative hashes, templated prompt, role order, workflow or endpoint identity, effective settings, optional seed and authorized spend | Compile only for the selected target. Verify current plans and sources again at dispatch. Keep transient provider IDs in an owned local receipt. |
| `VideoTakeV1` | Source intent and execution hashes, attempt, returned media hash, native probe, delivery transform, actual usage if available, status and review | Save every take separately. Store equivalent receipts with limited provenance for manual imports. A reviewed source and a new render require separate decisions. |

**Implementation path**

1. Add a read-only planning operation next to preflight. Restrict it to the current project, shot, expected version and owned render ID. Extend the existing adapter descriptor with video capability lookup. Render choices from the response. Keep secrets, upload calls, node names, remote endpoints and local file paths behind the service boundary.
2. Move the new route's prompt formatting, frame mapping and attachment rules into its adapter. Reuse `IGenerationAdapter` and `IRecoverableGenerationAdapter` for execution and recovery. A provider with a familiar protocol can often add a tested profile. A different protocol still needs code and contract tests. Register only reviewed adapters. Never execute provider definitions from an imported project.
3. Select and freeze an execution plan, check it on the server in preflight, dispatch and recovery. A profile digest mismatch, changed reference or price above consent invalidates the pending plan. Preserve version 4 packets with their original readers and exact H3 guards. Show **Try another model** as a new preparation from the original inputs. Missing old sources require explicit relinking.
4. Reuse job leases and content-addressed storage. Persist provider ID before polling, download only that result, deduplicate by attempt and content, and handle restart without creating a second job. If submission is uncertain and no ID was saved, mark it for reconciliation. A new paid submit needs a new decision. A stale result can be inspected but never made current automatically.
5. Verify native video with [VideoMediaProbe](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/VideoMediaProbe.cs) and use [VideoDeliveryConverter](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/VideoDeliveryConverter.cs) where supported. Add a new production-source contract with three explicit branches for legacy Max, verified provider native output and reviewed external or engine renders. Require source hash, exact shot and format checks, delivery probe and human approval per branch. Some services have only one size. A verified promotion can use the very same accepted pixels, avoiding a new performance and bill. Show native vs delivered dimensions and any upscale.

**A test for extensibility.** Register a fictional image-only profile through the ordinary registry in a test. It must appear without editing the scene, shot schema or video component. It must refuse follow-motion in the UI and via direct API. Then use an offline fake video profile with a different duration grid and no seed. The only changed code should be profile registration and test fixtures when the protocol is already supported. Approve neither profile for real submission.

**Creative comparison.** Changing the director’s instructions creates a new intent revision with a link to the same motion source. A different provider can compile the same intent. Changing only a guide derivative creates a new execution record. Use the same uncropped source and semantic brief for cross-model comparisons, with a recorded map of any unavoidable conversions. Compare timing, likeness, continuity, cost per accepted second and cleanup time. Keep budget, duration and acceptance conditions constant. Seed equality has no meaning across providers. Save results by model version, shot type and reviewer so future recommendations reflect evidence. A model update starts a new comparison, leaving old approvals intact.

### Ownership and minimum fields

| Owner | Data to add or reuse | Invariant |
| --- | --- | --- |
| Framewright scene | Stable performance ID, immutable revision, project, scene, actor instance, model revision, rig fingerprint, clip hash, action spans, anchors, timing, constraints, locks and rationale | Actor identity and wardrobe survive approved stand-in replacement. Placement alone gives no authority. A new rig invalidates compatibility until rechecked. |
| Motion source | Source rate, clip name, source in/out, rights evidence, authored rig, trim-in basis, blend window, root policy and style | Keep original motion at source precision. Display shot frames to the artist. A segment has one owner of travel. |
| Interaction | Named hand or sole, prop instance and revision, local target transform, contact interval, tolerance, optional pole and a release event | Each contact is evaluated against the moving target. Reject unreachable or contradictory constraints visibly. |
| RAC | Native character, mappings, motion packet, recipe, tool hashes, source licenses, calibrated rig, baked GLB/FBX and evidence | RAC handles coordinate conversion, retargeting, deformation and contact solving. A browser profile does not confer game readiness. |
| Shot and provider | Binding and snapshot hashes, performance revision, camera/range, selected render job and asset, derived reference hash, conditioning method and version, model/workflow identity, optional seed and approval history | Changing an input creates a new take. Keep the exact prior references for promotion and reject stale results becoming current. |
| Game delivery | Stable clip ID, revision, source and destination skeleton identity, artifact hash, unit basis, extraction policy, markers, events, contact curves, blend/interrupt windows, review and rights receipts | Reimport updates the intended clip once, preserves unrelated assets and refuses unknown or mismatched inputs. |

**Persistence.** Add project-scoped performance, immutable revision and active-instance binding records in [StudioDbContext](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Persistence/StudioDbContext.cs). Start with a versioned validated payload for ordered spans, events and constraints. Keep the legacy single-clip path for old scenes. Disallow two simultaneous sources for one instance. Existing clips can open as a read-only one-span projection. Write a new revision only on explicit Save.

Use expected scene and performance versions, atomic saves and idempotency keys. Extend [database initialization](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Persistence/StudioDatabaseInitializer.cs), pre-migration backup, [project import and ID remapping](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/PortableProjectImportService.cs), working-package export, asset usage accounting and restore tests together. Hash durable content separately from remapped local IDs. Recompute project-local binding hashes on import, keep original provenance and require revalidation if media is missing. A recovered old project must still produce the original single-clip result.

**Approvals.** Store separate decisions for motion, video and game delivery keyed by exact dependency hashes. Lock contact windows, prop anchors, camera, timing or casting independently. A change to a locked value is rejected unless the artist explicitly opens a new revision. A camera-only revision reopens framing and video. A rig or contact change reopens motion and both consumers. A new seed, provider or profile changes only the video candidate. A gameplay blend change reopens game acceptance only. Preserve the existing requirement to approve a current bound still before scene rendering.

**Manual and assisted work.** Use [SceneWorkspace](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/components/SceneWorkspace.tsx) for the selected actor, segment track, timing sheet, event pins, contact target selection, compare and send-back. Keep the film/audio timeline separate. A manual edit and a Director Mode proposal must call the same application service. Extend [scene direction](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/SceneDirectionService.cs) and [WebMCP](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/storyboard-studio-web/src/webmcp.ts) with a read-only context and a bounded performance proposal. Bind actor, camera, time, range, state token, revisions and preserved locks. Show a before/after diff. Applying an edit may not approve, render, install or ship. Reject stale and cross-project proposals, and keep every saved result editable disconnected.

**Source of truth for animation.** Framewright should have a fast preview evaluator. For a finished multi-segment performance, publish one baked candidate with a mapping back to each input span and event. Bind that evaluated revision for capture. Compare the preview against the reopened bake before approval. Keep named source clips and exit poses for games. A final baked movie performance alone is insufficient for responsive play.

## 6. Where each tool belongs

| Candidate | Decision and integration point |
| --- | --- |
| [Quaternius UAL](https://quaternius.com/packs/universalanimationlibrary.html), existing licensed clips and recorded performances | Start with the compiler's existing [Character02 profile](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/profiles/animation/workflows/character02.json) as a structural example. Verify actual clip coverage and rights for each source. For the door, record or author the specific grip and reaction if the library lacks it. Never force a generic reach to fit an impossible target. |
| [RAC compiler contract](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/BROWSER_STUDIO_CONTRACT.md) and [animation workflow code](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/src/reference_asset_compiler/animation_workflow.py) | Use the existing recipe, derive, measure, compare, review and package capabilities. Prototype the missing studio-facing request/receipt inside RAC first. The browser contract does not promise general retargeting. Pin and consume the proven interface in Framewright. |
| [Kunpeng Director](https://github.com/pengfeiqiao/kunpeng-director/blob/main/packages/core/src/motionTemplates.ts) and [CozyClay](https://github.com/HaD0Yun/CozyClay/blob/main/src/motion3/schema/spec-examples.js) | Study their editable actions, anchors, reversible edits and measured goals. Implement the concepts with Framewright's own types. The motion spec examples are for CozyClay's earlier compiler. Keep AGPL source out of the MIT application unless separately reviewed. |
| [Digital X-sheet](https://everylittletool.com/animation/exposure-sheet) and [Blender Studio](https://studio.blender.org/tools/artist-guide/shot-production/animation) | Use frame rows for actors, props, sound and camera, with blocking, movement and polish reviews inside the existing editor. No separate production tracker is required for the pilot. |
| [Kimodo SOMA RP](https://huggingface.co/nvidia/Kimodo-SOMA-RP-v1.2) | Later candidate for underconstrained motion or transitions. Use sparse poses, hand/foot targets and paths. Bake, retarget and review against the native rig. NVIDIA's model license is absent from RAC's current strict-open allowlist. Verify all model, data and dependency terms before any separate opt-in integration. Do not silently loosen the policy. |
| [FlowHMR](https://huggingface.co/fafsaf1/flowhmr-0.46B) and [capture dependencies](https://github.com/flowhmr/flowhmr/blob/main/docs/install.md) | Treat as research until cleared. The card limits weight use and separately discusses outputs. SAM 3D Body and SMPL-H have their own requirements. A commercial output statement alone cannot clear the processing chain. Start with admitted motion and use personal footage as visual reference when needed. |
| [Rokoko](https://create.rokoko.com/), [DeepMotion](https://www.deepmotion.com/animate-3d), [Cascadeur](https://cascadeur.com/help/tools/physics_tools), Blender | Optional capture or cleanup round trips. Begin with explicit file exchange and proof of source and export permissions. A returned take is a new candidate. No silent cloud upload, proprietary dependency in the baseline, or inferred rights. |
| [HY-Motion](https://github.com/Tencent-Hunyuan/HY-Motion-1.0) and [MoCapAnything](https://animotionlab.github.io/MoCapAnything/) | Defer. Evaluate a second human generator only if it wins the same shots on quality or cleanup time. Nonhuman rigs need their own profile, contacts and acceptance suite. |
| [Unreal Game Animation Sample](https://dev.epicgames.com/documentation/unreal-engine/game-animation-sample-project-in-unreal-engine), [Motion Warping](https://dev.epicgames.com/documentation/unreal-engine/motion-warping-in-unreal-engine) and [Notifies](https://dev.epicgames.com/documentation/unreal-engine/animation-notifies-in-unreal-engine) | Study the engine version that matches the test project. Start with a state machine and interaction montage, timed events and bounded target alignment. Evaluate motion matching when directional and transition coverage justifies a database. Keep engine runtime logic in the game. |

**Admission and cost.** RAC's [recipe validator](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/src/reference_asset_compiler/animation_workflow.py) checks specific license identifiers, bound artifacts and role coverage. Code, weights, body models, training data, capture rights and distribution rights are separate checks. Keep evidence hashes and an explicit eligible-use decision. A missing dependency blocks only that route. An owned capture may still need an explicit policy decision. Do not relabel it CC0 for convenience. Pin optional dependencies and record license versions. Verify applicable terms before distribution.

## 7. Delivery sequence and acceptance ledger

Each row is a proposed reviewable increment. Evidence from the existing repositories supplies a baseline only. Track all three kinds of approval from the first session. A delayed H3 test cannot block a local contact test or an isolated Unreal comparison. Do not advance a dependent live path on a fixture result alone.

| ID / owner | Depends on | Smallest useful change | Exit evidence | Status |
| --- | --- | --- | --- | --- |
| P00 · Framewright | Existing fixtures | Record playback parity, provider plan fixtures, available H3 graph evidence and a simulated game replay in the [P00 results](#p00-results-to-fill-in-the-local-checkout). | Failing or passing reproducer for each offline hypothesis. Record live gaps explicitly. | `CONTRACT_VERIFIED` 2026-12-17 · offline baseline recorded; first divergences in [P00 results](#p00-results-to-fill-in-the-local-checkout). No live or human evidence by design. |
| P01 · Framewright | P00 | Align root, seam, STEP and time sampling. Compute moving actor placement for blocking. Check skeleton identity for new cross-model bindings. | Browser, server and exact-frame capture agree on transforms. Reopen a legacy scene. | `CONTRACT_VERIFIED` 2026-12-17 · versioned scene motion, shared golden vectors and a scene evaluation path; browser, server and still capture agree at 0 mm; legacy scenes reopen as drawn. See [P01 results](#p01-results--one-character-moves-the-same-way-everywhere). No human or live evidence. |
| V01 · Framewright | P00 | Select a pinned existing guide. Show read-only plans for H3, Muse and an incompatible profile in the same video panel. | No uploads. Change destination, save, reopen and preserve source identity. Direct API rejects incompatible modes. | `CONTRACT_VERIFIED` 2026-12-17 · a shot pins its guide take; H3, Muse (planning only) and an image-only route are planned from one source with no provider call; the choice survives reopen, restart, upgrade and packages; incompatible modes are refused. See [V01 results](#v01-results--a-pinned-guide-and-read-only-destination-plans). No human or live evidence. |
| V01a · Framewright | V01 | Add local guide export and manual result import. Implement isolated H3 translation and diagnostics behind the new plan. | Reimport, stale take rejection, historical packet regression tests and offline coverage checks. Live H3 experiments recorded separately. | NOT_STARTED |
| V01b · Framewright | V01 | Add the gated Meta adapter, server-side credential slot, explicit upload approval, owned jobs, probe and recovery. | Mock the entire protocol first. Confirm one authorized 5 s reference edit separately. Reopen the exact take. | NOT_STARTED |
| G01 · RAC / isolated UE | P00 | Establish one cleared baseline using existing RAC authoring and an Unreal sandbox. | Existing clip, root and event traces compared after reload. Capture turn and cancel failures. | NOT_STARTED |
| P02 · Framewright | P01 | Add Performance to the scene. Save and reopen a one-clip track, events, handle anchor, independent cast and locks. | Change one beat, undo, refuse a stale write and restore from a working package. | NOT_STARTED |
| P03 · RAC first | P02 contract, G01 rig | Produce one bounded interaction candidate and a versioned receipt. Include explicit target calibration, contact intervals and source-to-output event times. | Corrected and baseline clips, reopened GLB/FBX, measured contact and unchanged mesh/bind evidence. Unreachable anchors fail clearly. | NOT_STARTED |
| P04 · Framewright | P02, proven P03 interface | Queue the compiler job, validate and compare its result. Add action spans, match transitions and support a small reusable action library. | Manual HALL-010 playback, rejection and one local correction survive restart. Approved clips remain immutable. | NOT_STARTED |
| V02 · Framewright | P04, V01a, V01b | Compare H3 and Muse on the same guide. Verify reviewed production sources, preserve Max and cut LOOK-030 with the wide shot. | Event and appearance comparisons at source and final resolution. Human picture and sound review, then final export. | NOT_STARTED |
| G02 · Framewright / game | P04, G01 | Export a versioned motion package, import in a sandbox and test controlled movement, warping and interruption. | Correct skeleton, curve and event round trip. Cooked playtest at target rates, performance trace and human verdict. | NOT_STARTED |
| P05 · Framewright | P04 | Add context-bound proposals for a selected actor and range. Show preserved locks and changed spans. | Real host and manual paths produce equivalent saved state. Reject and reconnect without losing work. | NOT_STARTED |
| P06 · All owners | V02, G02, P05 | Repeat TURN-020 and LOOK-030 across the three outputs. Add a second proportionally different compatible rig. | Independent decisions in every applicable column. Recovery and packaging checks pass. List blocked capabilities. | NOT_STARTED |

**Order for one developer.** Take P00 first. Rotate through P01, V01 and G01 before building the larger UI. Try the manual return in V01a and Meta in V01b on existing sources while P02-P04 connect the motion tooling. Keep the two provider increments independent. Alternate V02 and G02 against the very same candidate. Split cross-repository work into separately reviewed changes. P05 is optional for a manual pilot. No release inherits a pass from another column.

### P00 offline baseline

Work only in Framewright tests, fixtures and this ledger. The goal is to find the first observable divergence in each path. A test that reproduces a defect is useful evidence. Preserve the expected value and the failure. Do not change the runtime, remove guards or silently weaken assertions to turn it green.

**3D playback**

Run the existing Step forward asset through the real viewport and the API. Use the same instance placement, time, clip and units. Subtract each instance’s start position before comparing the two lanes. For identity rotation, unit scale and a non-looping two-second clip, use these expected +Z displacements.

| Scene time | Hold object | Offset object | Extracted travel remaining in the local root |
| --- | --- | --- | --- |
| 0 s | 0 m | 0 m | 0 m |
| 1 s | 0 m | 0.30 m | 0 m |
| 2 s | 0 m | 0.60 m | 0 m |

Compare world-space pelvis, hand and foot as well as the transform that owns travel. Where the API returns local data, compose it once using the documented basis. Report the first mismatching time, instance, landmark, axis, expected value, observed values and delta. The 1 mm alarm applies to matched positions. Record any missing instrumentation as untested.

- Probe the loop at 2 s minus one frame, exactly 2 s and 2 s plus one frame. Log the sampled clip time and world travel separately. Preserve both actual endpoint behaviors if they disagree. Accumulation policy belongs to P01.
- Exercise an interior STEP key before, at and after the key. If needed use a separate tiny test track with distinct values at 0, 1 and 2 s. At 1 s the value must be the key at 1 s. Leave the shipped GLB unchanged.
- Keep a strict late API query separate from a held scene pose. Record whether blocking, capture, reopening and a backward seek were actually observed. A test of a second implementation of the formula cannot establish viewport parity.

**Video**

Freeze one test selection with a stable job, binding, asset, source digest, ordered roles and range. Offer a newer decoy completed render. Record what the current selector actually uses and what the proposed selection should retain. Use synthetic identifiers and deterministic bytes if there is no local approved take. Label that substitution. Never claim real media validation from a synthetic record.

| Offline check | Expected result | Boundary of the evidence |
| --- | --- | --- |
| Current H3 path | Run existing duration, guide count, adapter, packet and preflight or dispatch guard tests where available. Inspect the checked-in workflow and any safely available offline resolution. | Distinguish graph declarations, resolved job data and loaded weights. Leave absent evidence open. |
| Raw vs padded H3 | At 120 frames the last complete group ends at a count of 107 (`17 × 6 + 5`). Frames 107–119 lack direct guidance. Append four copies of frame 119 only on the test derivative. The padded guide exposes 124 frames (`17 × 7 + 5`). Both delivery ranges stay `[0, 120)`. | Assert the original selection and bytes survive. Keep timing, padding, the 13-frame coverage gap and delivery length distinct. |
| Muse Video 2 | One silent 5 s guide plus one 5 s output at 8 cents per second each gives 80 cents estimated and zero spent. Plan 1280 × 720 at 24 fps, with look and cast images. | Use local fixture pricing. No submission, credential check, generated sound or real return. |
| Image-only profile | Motion guidance is unavailable, with a reason. No fallback to a still, queue entry or dispatch. | A fixture rejection proves only the simulated rule unless the current production guard was actually exercised. |
| Isolation | Same neutral intent and source across profiles. Distinguish destination plans and derived media by content. Exclude settings, tags, seeds, prices and replay probes from the creative brief. | Fail on any attempted external request or provider upload, including calls to a locally configured provider. Count attempts, including failed calls. Require zero provider requests and uploads. Local test traffic stays on loopback. |

**Gameplay simulation**

Use source time for event crossings. In a continuous replay, tick zero is the starting instant. Fire every event crossed in order exactly once, even across a dropped tick. A repeated sample or paused scrub emits nothing. At 60 Hz the expected ticks are 105, 120, 150 and 205. At 30 Hz they are 53, 60, 75 and 103. Round up on the first crossing. Include the 120 Hz probe if available.

The following are sample cancellation points for this simulation. Suppress future action markers once canceled. The knock here is an action marker. A separate world sound can still occur after the action ends. Cleanup of an interrupted grip is distinct from the authored release marker.

| Cancel at source frame | Action markers delivered | Expected cleanup |
| --- | --- | --- |
| None | Grip 42, knock 48, release 60, rear foot plant 82 | One normal release. Grip and attachment clear. |
| 36 · before grip | None | Nothing to detach. |
| 54 · during contact | Grip 42, knock 48 | Clear grip, attachment and any simulated IK once. No second release at 60. |
| 72 · after release | Grip 42, knock 48, release 60 | No further detach. Suppress the pending plant for this action. |

Replay beyond frame 82 after each cancellation and repeat the cancel signal. Assert no stuck state or duplicate side effects. These traces say nothing about an Unreal build, collision response or the feel of movement.

### P00 results to fill in the local checkout

Record commit, tool versions, commands, fixture hashes and isolated test setup once. Preserve earlier rows on a rerun. Use one row per check when results differ. Keep real observations, simulation results and unknowns separate. The rows below record the first local run, on 17 December 2026.

**Run record (2026-12-17).**
- **Code tested:** local `main` at `7362adb`. It is 32 dependency bumps behind `origin/main` `802883f`, the plan's reviewed commit. Outside the package manifests and lock files, `git diff 7362adb 802883f` is empty. `802883f` could not be built offline: its web typecheck needs `typescript-7`, which is not installed. The tests are on branch `test/directed-performance-p00`, in a plain clone, so the artist's uncommitted edits on `feat/blockout-to-frame` stayed untouched.
- **Tools:** .NET SDK 10.0.203, Node 22.15.0, Playwright 1.64.1 (Chromium build 1248, WebKit build 2370), TypeScript 6.0.3, Python 3.11.9 (fixture build only), Windows 11 Pro 10.0.26300.
- **Packages:** `dotnet restore --locked-mode` from the local NuGet cache only. The web packages are the ones already installed in the checkout. They differ from `7362adb`'s lock in 23 packages (for example `@types/three` 0.186 against 0.187), and `@isaacs/nonrecursive-glob-match` is absent. `npm run build` still passed. Nothing was downloaded.
- **Isolation:** backend tests use `StudioApiFactory` temporary data roots, with ComfyUI at `http://127.0.0.1:1` and submissions off. The video test also gives every application HTTP client a handler that counts the attempt and then refuses it. The browser journey uses `scripts/run-e2e-server.ps1` on `127.0.0.1:5180`, with its own data root, ComfyUI at `127.0.0.1:1` and every submission switch off. The shell routed any proxy-aware request to a dead `127.0.0.1:9` and exempted only loopback. No credential, provider, GPU or ComfyUI queue was touched.
- **Fixtures:**
  - `fixtures/glb/rigged-figure.glb` `828cff05…67e8`, `clip-arm-raise.glb` `5b6f9223…8df3` and `asymmetric-block.glb` `abeb2f6f…3c60`: shipped, unchanged.
  - `fixtures/glb/clip-step-keys.glb` `58983351…6f2`: new. `build_step_clip.py` builds it from `build_rigged_figure.py`. Every sampler is `STEP`: Hips z 0 / 0.30 / 0.60 m and LeftUpperArm 0 / 45 / 90° about Z, keyed at 0, 1 and 2 s.
  - `fixtures/performance/hall-010.performance-test.json` `75c861fc…d42d`: section 3's vector, verbatim.
- **Tests:**
  - `DirectedPerformanceP00PlaybackTests` (4)
  - `DirectedPerformanceP00VideoTests` (4)
  - `DirectedPerformanceP00GameplaySimulationTests` (22)
  - `e2e/directed-performance-p00.spec.ts` (desktop Chromium and iPad Pro 11 WebKit)
- **Baseline before any P00 file:** `SceneMotionApiTests`, `BlockoutMotionTests`, `GenerationAdapterContractTests` and `SceneBlockingTests` passed, 94 of 94.
- **Commands** (PowerShell equivalents, run from the repository root):
  - `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~DirectedPerformanceP00"`
  - `npx playwright test directed-performance-p00.spec.ts`, from `src/storyboard-studio-web`
- **Results:** the final run passed 124 of 124 backend tests (the 30 P00 tests plus the 94 baseline tests) and `npm run check`. The browser journey passed 4 of 4: desktop and tablet, each run twice (`--repeat-each=2`). An earlier tablet run failed while waiting for objects to be posed, which exposed the late-load race in the table below. Apart from Node type definitions (`@types/node` is not installed), the spec type-checks cleanly, and the existing journeys that read fixtures from disk fail the same way. Each test pins today's observed value and names the value the plan expects, so P01 will turn a pinned divergence red. That change is the signal to flip the expectation on purpose.

| Path | Observed in current code | Simulated or fixture result | First mismatch or pending check | Evidence and status |
| --- | --- | --- | --- | --- |
| 3D playback · Offset | **API:** the object travels +Z 0, 0.30 and 0.60 m at 0, 1 and 2 s. `rootOffset` reports the same travel once. The local root stays at rest (0 m). World Hips, LeftHand and LeftFoot equal object position plus joint, within 1 mm. **Viewport:** the drawn LeftHand matches the API world hand within 1 mm at 0, 0.95, 1, 1.05, 1.95 and 2 s, in both browsers. | — | None for the matched landmark. The viewport carries the travel in the root bone, the API in the object. Neither the instance transform nor the local root can be read from the browser. | D + A, desktop Chromium and iPad WebKit. Matches. |
| 3D playback · Hold | **API:** the object and root stay still (0 m travel). **Viewport:** the mixer plays the root translation anyway, so the drawn hand travels +285, +300, +315, +585 and +600 mm at 0.95, 1, 1.05, 1.95 and 2 s. | — | **First mismatch:** Hold, 0.95 s, LeftHand world z, API 0.000 m against viewport 0.285 m, Δ +285 mm. On the plan's 0/1/2 s grid: at 1 s, 0.000 m against 0.300 m, Δ +300 mm. The plan expects 0 m, so the viewport is wrong. | D + A. Diverges. |
| 3D playback · loop seam | **API:** 1.9583 s → 0.5875 m. **2.0 s → 0.600 m: the end pose, with no wrap, because elapsed equals the trim.** 2.0417 s → 0.0125 m. 1.95 s → 0.585 m. 2.05 s → 0.015 m. **Viewport:** agrees at 1.95 and 2.05 s. At exactly 2.0 s its modulo clock draws the start pose. | — | **Mismatch:** Loop Offset, 2.0 s, LeftHand world z, API 0.600 m against viewport 0.000 m, Δ −600 mm. Both endpoint behaviors are kept; the policy belongs to P01. The UI scrubs in 0.05 s steps, so the browser was probed at ±0.05 s rather than ±1 frame. | D + A. Diverges. |
| 3D playback · past a non-looping end | **API:** returns 400 at 2.0417 and 2.05 s ("This object's clip runs for 2 seconds at its own speed"). It answers on the last key. **Viewport:** holds the end pose (Offset 0.60 m). | — | These are two separate policies by design. The strict query was not weakened, and the held pose is not compared. | D + A. Recorded. |
| 3D playback · interior STEP key | `clip-step-keys.glb`. Before the key (0.9583, 0.95 s) and after it (1.0417, 1.05 s), the API and viewport agree. **Exactly at 1.0 s the API returns the previous key** (`ClipSampler.cs:114` compares with `<`): 0 m travel, arm at rest. The viewport returns the key's own value: 0.30 m, arm at 45°. | — | **Mismatch:** Step key Offset, 1.0 s, z, API 0.000 m against viewport 0.300 m, Δ +300 mm. Arm, LeftHand world, API (4.710, 1.490, 0) against viewport (4.555, 1.865, 0), Δ (−155.2, +374.8, 0) mm. glTF requires the key's value, so the API is wrong. | D + A. Diverges. |
| 3D playback · backward seek and reopen | After the sweep, seeking back from 2.05 to 1 s draws exactly what the forward sweep drew, for all five clip instances. So does reloading the page and reopening the scene. | — | — | A, both browsers. Matches. |
| 3D playback · posing after a model loads | In `SceneViewport.tsx`, a model's load callback (line 535) syncs and redraws but never re-poses. Only the clip-file load, capture and floor drop call `animate`. **In 5 of 8 openings, one to six objects were still in their rest pose 5 s after loading, and missing from `data-posed`, until the playhead moved.** That includes the rigid prop, which has no clip. | — | **Divergence:** when a scene opens, or a model arrives late, the view can show the rest pose instead of the pose at the playhead. This is visible for any clip whose first frame is not the rest pose. The journey records it per opening and moves the playhead only when it occurs. From the code, capture calls `animate` itself, so capture is unaffected; that was not run. | A, both browsers. Diverges (load-order race). |
| Video · freeze and source identity | HALL-010 has 120 frames at 24 fps. It was frozen once, and the frozen record holds the take job, asset, content hash, binding, the 120-frame reference video, `framesRead` 107 and three ordered pictures (start frame, character, wardrobe). The brief holds the direction and none of the profile fields. The packet survives a restart byte for byte. The take and image bytes are synthetic, so real media validation is not claimed. | — | — | D + A (real persistence and restart). Matches. |
| Video · selector and decoy | The artist re-renders the blockout still and take, giving a newer completed take. **The current selector picks the newest finished take, so any new preparation would follow the decoy.** The frozen packet keeps the original take. Preflight of that packet still passes and does not mention the newer take. | — | **Divergence:** the plan wants the reviewed source pinned (V01). Today the reviewed source holds only after something is frozen. | D + A. Diverges. |
| Video · H3 guards | H3 preflight shows "Prepared for this engine" as Pass and "Blockout take is the one it was prepared with" as Pass ("H3 reads the first 107"). `BlockoutMotion` gives `AlignedLength(120)` 124, `FramesRead(120,120)` 107 and `FramesRead(124,120)` 124. The checked-in graph (`workflows/h3-video-reference.json`, `785ff00e…55a1` as checked out with CRLF; `fc18ca13…f02b` as the committed LF content) declares fl2va weights, `MiniMaxH3ReferenceToVideo` at `{{VIDEO_LENGTH}}`, `ImageFromBatch` trimming back to `{{VIDEO_LENGTH}}`, and silent output. | **H3 (fixture):** the raw read is 107 of 120 guide frames, so frames 107–119 are unguided. A test derivative holds frame 119 four more times, giving 124 frames, all read. The original 120 frames and their hash are unchanged. Delivery stays at 120 in both cases. | The graph is a declaration only. No resolved job JSON, loaded weights or H3 frame read was observed. | D. Matches the plan's arithmetic. |
| Video · image-only refusal | The production guard was exercised with `openai-gpt-image`, the closest existing image-only engine. Preflight blocks on engine, adapter and provider readiness. Dispatch returns 400 ("This video follows the blockout take's motion…"). The job and manifest counts are unchanged. | **Image-only profile (fixture):** `Unavailable`, with a reason. It sends nothing and makes no estimate. | No image-only video profile exists in the code. The fixture proves only the planned rule. | D + A. Matches. |
| Video · Muse Video 2 | No Muse adapter exists in the code. | **Muse (fixture):** 1280 × 720 at 24 fps. One silent 5 s guide plus a 5 s output at the plan's 8 ¢/s each: **80 ¢ estimated, 0 spent**. It sends guide, look and cast, with no audio and no seed. All four fixture plans share one intent digest and one pinned source. Changing price, replay rate or profile expectations does not change the intent. | The rate card is the plan's dated snapshot, not checked live. | D (fixture only). |
| Video · attempted provider calls | Counted on every application HTTP client: **0** while planning and freezing, for the decoy, for the image-only preflight, for the refused dispatch and across the restart. **Each H3 preflight made 19 attempts:** 18 `GET /object_info/<node>` and one `GET /system_stats`, sent to the configured ComfyUI (here the dead test endpoint, refused in-process). There were no POSTs and no prompt, upload, queue, history or interrupt calls. The unanswered checks count only as "Review", so preflight still reported Ready. | — | **Divergence:** the plan's isolation rule requires zero provider requests, "including calls to a locally configured provider". H3 preflight is not provider-silent. | D. Diverges. |
| Gameplay · crossings | Framewright has no gameplay runtime, so nothing ran in code. | **Simulation:** each marker fires once, in order, on its first crossing. At 30 Hz: ticks 53, 60, 75, 103. At 60 Hz: 105, 120, 150, 205, matching the vector. At 120 Hz: 210, 240, 300, 410. Sampling every tick twice, or scrubbing across every event while paused, emits nothing. A dropped grip tick fires the grip on the next tick. A hitch over the knock and release fires both, in order, on the first tick after it. | Runtime crossings are pending (G01/G02). | Simulation, D. Not a runtime result. |
| Gameplay · cancellation | No runtime test. | **Simulation, at 30, 60 and 120 Hz, with the cancel repeated every 7 ticks:** <br>• No cancel: four markers and one normal release. <br>• Cancel at 36: nothing delivered, nothing to detach. <br>• Cancel at 54: grip and knock, then one cleanup of grip, attachment and IK. No release at 60, no plant. <br>• Cancel at 72: grip, knock and release, no cleanup, plant suppressed. <br>In every case nothing stays held and no side effect repeats. | Unreal, collision, IK and feel are pending (G01/G02). | Simulation, D. |

**Detection check.** Each defect below was introduced in the clone, the matching tests were run, and the file was then restored:

| Defect introduced | Caught by |
| --- | --- |
| `ClipSampler.cs` STEP lookup made glTF-correct (`<` to `<=`) | STEP-key playback test (1 of 4 failed) |
| `SceneMotionService.cs` wraps a loop on the seam (`>` to `>=`) | Seam, 0/1/2 s and late-query playback tests (3 of 4) |
| `BlockoutMotion.cs` selector takes the oldest take | HALL-010 freeze and decoy test (1 of 4) |
| `BlockoutMotion.FramesRead` grid off by one (108 instead of 107) | All 4 video tests |
| Simulation crossing rule made late (`>=` to `>`) | 9 of 22 simulation tests |
| `SceneViewport.tsx` loop clock uses the API's rule | Browser journey at the seam assertion: Loop Offset Δ 0 mm, where −600 mm is pinned. The first attempt stopped earlier, in setup: one of six objects was never posed. That was the late-load race above, not the sabotage. Against the final journey, which records the race and moves the playhead when needed, the sabotage failed at the seam assertion. |

**Not observed in P00, left open:**
- Browser-side pelvis, foot, object transform and local root. The viewport publishes only the clip's watched hand, as `data-posed`.
- Blocking descriptions of a moving actor.
- Exact-frame capture.
- Rotated or scaled instances.
- Playback-time input at exact 24 fps frames.
- Resolved H3 job JSON, loaded weights, real media decode and real H3 frame reads.
- Any Muse or other hosted-provider protocol.
- A runtime or Unreal replay.
- Physical stylus and human review of the browser journey. The screenshots and measurements were AI-read.

Recommend P01 first if the same source moves differently between evaluators. If parity holds and the active obstacle is selecting a guide or switching a profile, recommend V01. If native motion or interruption is the limiting factor, recommend G01 once the required rig is available. If a required baseline is missing, list the smallest remaining P00 check. Stop before starting further work.

**Recommendation (2026-12-17): P01.** The same source moves differently between the two evaluators in three places: Hold (+300 mm at 1 s), the loop seam (−600 mm at exactly 2 s) and an interior STEP key (+300 mm at 1 s). The viewport also skips posing a model that loads late. P01's reproducers are the P00 tests. Carry two video findings into V01: the selector follows the newest take, and H3 preflight queries ComfyUI. Decide whether preflight may ask a local provider, or move that check behind an explicit action. G01 still needs its rig. No required P00 baseline is missing.

### P01 results · one character moves the same way everywhere

Recorded on 17 December 2026. P00's tables above are kept as the baseline they recorded.

**Run record (2026-12-17).**
- **Code tested:** branch `feat/directed-performance-p01`, cut from `test/directed-performance-p00` (`1252be2`) on local `main` `7362adb`, in the same plain clone. The artist's checkout and its uncommitted edits on `feat/blockout-to-frame` were not touched. The commit is named in the checkpoint below.
- **Tools, packages and isolation:** as for P00. Nothing was downloaded. No credential, provider, GPU or ComfyUI queue was touched.
- **Fixtures:**
  - Unchanged: `rigged-figure.glb`, `clip-arm-raise.glb`, `asymmetric-block.glb` and P00's `clip-step-keys.glb`.
  - New: `fixtures/glb/clip-other-proportions.glb` `a20b99a4…0546`, built by `build_proportion_clip.py`. It is the rigged figure with the left upper arm 5 cm longer (`LeftLowerArm` at 0.33 m instead of 0.28 m). It keeps the same seventeen bone names and both clips, so only its `rac-skeleton-v1` fingerprint differs. A rebuild gives identical bytes.
  - New: `fixtures/motion/scene-motion.golden.json` `af6532a8…36cb` (committed LF content): 31 hand-worked cases on three tracks. The rules they follow are in `fixtures/motion/README.md`.

**Decisions.** The plan left these open. They were made in this session without the artist and can be revisited.

1. **Every clip binding records its motion rules.**
   - **Version 1, legacy:** every binding saved before P01. The root keeps the clip's translation exactly as keyed, and the object stays at its saved transform, for Hold and Offset alike. That is how the viewport drew, captured and rendered every legacy still and take. P00's server answer for a legacy Offset (object travel, root at rest) was never stored or rendered, so the server now reports what was drawn.
   - **Version 2, scene motion:** every new binding.
   - Migration `20261217-scene-motion-version-v31` adds `SceneInstances.ClipMotionVersion`, with existing rows at 1, after the usual pre-migration backup. Old scene snapshots and portable packages without the field read as version 1.
   - A save keeps the version of a binding the scene already holds. Version 1 is refused for anything else.
   - Only the artist moves a binding to version 2, with "Use scene motion" in the clip panel. Nothing re-interprets an approved take.
2. **Clock.** Clip time is scene time × speed, measured from the trim-in. A loop's exact seam starts the next cycle: clip time back at the trim-in, cycle + 1, phase `Looping`. A clip that does not loop plays through its end inclusive. Past the end, the strict `motion-sample` query keeps its 400. The new scene evaluation, `GET /api/scenes/{id}/motion-evaluation?time=`, holds the end (phase `Holding`). That is the gap rule for a shortened clip inside a longer shot. Rigid parts hold their end there too. Negative and non-finite times are refused.
3. **STEP.** A time exactly on a key takes that key, as glTF requires. `ClipSampler` now compares with `<=`.
4. **Root and travel (version 2).**
   - The root is the shallowest joint. The pose keeps its height, so the pelvis bob stays. It loses its ground X and Z, travel and sway alike.
   - Travel is measured from the trim-in.
   - Hold plays in place. Offset advances the object by the travel. The object is the one owner of travel.
   - A moving loop adds one pass's travel per cycle. A held end keeps the whole pass.
   - The object composes its orientation and scale once: position + R(scale ⊙ travel), with R as Euler XYZ, as three.js composes it.
5. **Skeleton identity.** A new binding to another model's clip needs the same `rac-skeleton-v1` fingerprint; matching bone names are no longer enough. A missing fingerprint is refused too. A binding the scene already holds keeps its verdict.
6. **Blocking.** A version-2 Offset character is placed where its clip has walked it at the still's time, and the description's `placedAt` gives that time. Hold and legacy characters keep their saved placement.
7. **One formula in two languages.** `SceneMotion.cs` and `sceneMotion.ts` implement these rules line for line, and both pass the shared golden vectors.
   - The viewport evaluates motion locally, with no network call per frame.
   - It publishes `data-motion` on each draw: object position, clip time, cycle, phase, and the world positions of the root and of any joint named in `data-watch-bones`. A capture keeps its own record as `data-captured`.
   - A model that arrives after its clip is posed as soon as it is placed.

**Tests.**
- `SceneMotionGoldenVectorTests`: 31 cases plus a coverage check.
- `unit/sceneMotion.test.ts`: the same 31 cases, a coverage check, and seam continuity at 2, 4, 6 and 600 s, each ± 1e-9 s.
- `DirectedPerformanceP01PlaybackTests` (7).
- `DirectedPerformanceP00PlaybackTests` (4), flipped on purpose: the seam and STEP tests now assert the P01 values, under new names.
- `e2e/directed-performance-p01.spec.ts`, on desktop Chromium and iPad Pro 11 WebKit. It replaces `directed-performance-p00.spec.ts`, whose pins were P00's divergences. That file remains in commit `0a6e323`.

**Commands** (from the repository root unless noted):
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~SceneMotionGolden|FullyQualifiedName~DirectedPerformanceP01|FullyQualifiedName~DirectedPerformanceP00Playback|FullyQualifiedName~SchemaMigrationTests|FullyQualifiedName~SceneMotionApiTests|FullyQualifiedName~SceneBlockingTests"`
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore`
- `npm --prefix src/storyboard-studio-web run check`
- `npx playwright test directed-performance-p01.spec.ts`, from `src/storyboard-studio-web`

**Results:**
- Focused backend run: 80 of 80, including `SchemaMigrationTests`, `SceneMotionApiTests` and `SceneBlockingTests`.
- Full backend project: 656 of 656, twice.
- `npm run check`: typecheck, lint, format and 197 of 197 unit tests.
- Browser journey: 2 of 2 (desktop Chromium and iPad WebKit), on three separate runs as the journey grew.
- Full browser suite (`npx playwright test`, both browsers): 289 passed, 8 skipped by design (six desktop-only proofs on tablet, and model generation on both, which needs a test Python) and 1 failed. The failure was the tablet run of `scenes.spec.ts` "removing an object while its model loads". Its page closed during the first click on the Scene rail, before any scene code ran. Run alone it passed 8 of 8 (`--repeat-each=4`, both browsers). It is recorded as a one-off that did not reproduce, and was not baselined on `main`.
- `scripts/public-release-audit.ps1`: passed.
- Apart from Node type definitions, the new spec type-checks cleanly.

| Check | Observed | Evidence and status |
| --- | --- | --- |
| Hold and Offset side by side | Hold's object stays put. At 1 s its pelvis is at its own mark, 0.95 m up. Offset's object moves +0.30 m at 1 s and +0.60 m at 2 s, while its root stays at rest relative to the object (pelvis +0.60 m at 2 s). Past the end the evaluation holds 0.60 m (`Holding`), and the strict query still answers 400 at 2.05 s. | D + A, both browsers. Matches. |
| Browser against evaluation | 8 clip objects × 9 times (0, 0.5, 0.95, 1, 1.05, 1.95, 2, 2.05 and 2.5 s) = 72 probes per browser. Object position and world Hips, LeftHand and LeftFoot: largest delta 0 mm, at the published 0.1 mm precision. Clip time, cycle and phase are identical in every probe. | A, both browsers. Matches. |
| Loop seam | At exactly 2 s: clip time 0, cycle 1, `Looping`, object +0.60 m. At 2.5 s: +0.75 m. The golden vectors keep the distance continuous within 1e-9 s of the 2, 4, 6 and 600 s seams. | D + A. P00's −600 mm is resolved. |
| Interior STEP key | 0.95 s → 0 m; 1 s → 0.30 m, the key's own value. The arm at 1 s equals the arm at 1.05 s and differs from 0.95 s. | D + A. P00's +300 mm is resolved. |
| Rotated and uniformly scaled | Turned (0, π/2, 0) and scaled 2: the walk runs along scene +X at twice the length. At 1 s the object is at −0.4 m from its −1 m mark, with the pelvis 1.9 m up. The server also checks the hand and foot. | D + A. Matches. |
| Nonzero trim | Trim-in 0.5 s: at 0 s the clip time is 0.5 and the object is on its mark. At 1 s it is +0.30 m. | D + A. Matches. |
| Shortened clip in a longer shot | A clip ending at 1 s in a 3 s shot holds +0.30 m through 2.5 s (`Holding`). The strict query answers 400 at 1.05 s. | D + A. Matches. |
| Exact-frame capture | A still was rendered at 1 s through "Render still for review", with the playhead left at 2.5 s. The capture's record equals the forward sweep at 1 s and the evaluation at 1 s for all 8 objects, 0 mm. | A, both browsers. Matches. Animated take frames use the same capture call but were not rendered. |
| Blocking description | `placedAt` is 1 for the six advancing characters and absent for the two that play in place. On the server, a turned walker's frame centre moves right between 0 and 2 s, and at 2 s it is exactly where the same figure stands when saved 0.6 m along. | D + A. Matches. |
| Backward seek and reopen | Seeking back to 1 s, and reloading the page, draw exactly the forward sweep's values. All 3 openings were fully posed within 10 s without touching the playhead (P00: 5 of 8 were not). | A, both browsers. Matches. |
| Playback without a network call per frame | Play ran to 1.96 s (desktop) and 2.2 s (tablet). The page made 0 `motion-sample` or `motion-evaluation` requests through the sweeps and playback. | A, both browsers. |
| Legacy scene, database | A scene was saved and its database put back to the pre-P01 schema (column dropped, migration row removed). After the upgrade every binding reopens as version 1 and plays as drawn. At 1 s Hold and Offset both stay at their saved spot, with the pelvis +0.30 m inside the pose. The loop wraps root and all, and the trim keeps the clip's own root position. A backup without the column was written first. A resave with a changed trim keeps version 1. A new version-1 binding is refused. Saving with version 2 upgrades one binding. Everything survives a restart. | D + real persistence and restart. Matches. |
| Legacy scene, package, in the browser | The P01 project was exported, every `clipMotionVersion` stripped (9 rows), its inventory rebuilt, and the package imported as a new project. 24 probes at 0, 1 and 2 s are all version 1 at 0 mm, with Offset at its saved spot and its pelvis +0.30 m. The legacy note shows. "Use scene motion" and Save move only Offset to version 2 (object +0.30 m); Hold stays at version 1. | A, both browsers. Matches. |
| Skeleton identity | `clip-other-proportions.glb` is refused for a new binding ("made for a different skeleton") and nothing is written. The figure's own clip binds. A binding already held, forced in the database, keeps its verdict on resave. | D. Matches. |

**P00's divergences, now.** Hold no longer travels: 0 mm at 1 s, where P00 measured +300 mm. On the loop seam the viewport and server both start cycle 1, with the distance kept; P00 measured −600 mm. On the STEP key both take the key's value; P00 measured +300 mm. A model that loads late is posed at once. The two P00 video findings (the selector follows the newest take, and H3 preflight queries ComfyUI) are untouched and belong to V01.

**Detection check.** Each defect below was introduced in the clone, the matching tests were run, and the file was restored and touched so the next build saw the restore. Afterwards the focused backend run passed 43 of 43, the unit file passed, and the browser journey passed.

| Defect introduced | Caught by |
| --- | --- |
| `ClipSampler` STEP lookup back to `<` | Golden STEP case and the P00 STEP test (2 of 43 failed) |
| `SceneMotion` loop forgets its covered distance (both axes) | 6 golden loop cases and the P00 seam test (7 of 43) |
| Travel measured from clip time 0, not the trim-in | 3 golden trim cases and the turned-and-trimmed test (4 of 43) |
| Legacy bindings evaluated under scene motion | 6 golden legacy cases, the legacy database reopen and the legacy package import |
| Object travel not turned or scaled by the object | The turned-and-doubled test and the blocking test (2 of 43) |
| Migration marks existing rows as scene motion | The legacy database reopen (1 of 43) |
| No skeleton identity check for a new cross-model binding | The identity test (1 of 43) |
| Blocking keeps the saved placement for an advancing character | The blocking test (1 of 43) |
| `sceneMotion.ts` STEP lookup back to `<` | Unit golden STEP case |
| `sceneMotion.ts` loop forgets its covered distance (both axes) | 6 unit golden loop cases and the seam-continuity test. A first attempt broke only X; the fixtures walk along Z, so it passed. That was a gap in the sabotage, not in the tests. |
| `SceneViewport.tsx` feeds legacy bindings through scene motion | Browser journey: legacy sweep, Trimmed at 0 s (legacy keeps the clip's root 0.15 m inside the pose). The first attempt deleted the version check outright; that left an unused import, so the build failed before any test ran. It was not counted, and was redone as a change that compiles. |
| `SceneViewport.tsx` moves the object without its turn and scale | Browser journey: Turned at 0.5 s |
| Capture poses the playhead instead of its own frame time | Browser journey: the captured frame's clock at 1 s (it drew 2.5 s) |
| A model that loads late is not posed when it arrives | Browser journey: 1 of 9 objects unposed 10 s after one of three openings. This depends on load order, so a run can miss it. |

**Not done, and limits.**
- The root's parents that are not joints (an armature node) are assumed to carry no transform. That holds for every fixture; it is unverified for compiled characters.
- Root rotation stays in the pose, and no yaw is extracted. A turning walk advances along the object's facing, not along the clip's turn.
- Only uniform scale was tested. A non-uniform scale composes per axis, untested.
- A cross-skeleton binding held before P01 keeps working and is not flagged.
- In the browser the legacy scene came from a stripped package. The legacy database was tested on the server, with a real restart.
- The Playback time control moves in 0.05 s steps. One-frame (1/24 s) offsets are covered by the server tests and the golden vectors, not by the browser.
- Animated take frames go through the same capture call as the still but were not rendered. Promotion, H3 and Max are untouched.
- The blocking description's frame placement was compared on the server. The browser checked its `placedAt` only.
- `data-motion` is built on every draw. Its cost was not profiled on a large scene.
- `scripts/verify.ps1` was not run: it restores and installs dependencies, which this offline session does not allow.
- No physical stylus or human review. The screenshots of the scene and the legacy note were AI-read. No provider, GPU or ComfyUI work.

**Checkpoint.** Local commits on `feat/directed-performance-p01`: `1c40e89` (server), `c42161f` (viewport) and this ledger. The checks above ran on exactly that code, before it was committed. The branch is fetched into the checkout as a ref only. Nothing is pushed or merged.

**Recommendation (2026-12-17): V01.** P01's exit evidence holds offline in both browsers. The goal's order is to rotate through P01, V01 and G01 before the larger P02 UI. V01 is dependency-ready and carries P00's two video findings: the selector follows the newest take, and H3 preflight queries ComfyUI. G01 still needs its rig and an isolated Unreal sandbox. P02 now has the motion version and the scene evaluation path it needs.

### V01 results · a pinned guide and read-only destination plans

Recorded on 17 December 2026.

**Run record (2026-12-17).**
- **Code tested:** branch `feat/directed-performance-v01`, cut from `feat/directed-performance-p01` (`c151eec`) in the same plain clone. The artist's checkout and its uncommitted edits on `feat/blockout-to-frame` were not touched. The commits are named in the checkpoint below.
- **Tools, packages and isolation:** as for P01 (.NET 10.0.203, Node 22.15.0, Playwright 1.64.1). The browser journey encodes its takes through the ordinary scene-render route with the workstation's FFmpeg (`N-118380-gca3550948c-20250129`). The backend tests use P00's stand-in encoder. Nothing was downloaded. No credential, provider, GPU or ComfyUI queue was touched, and every outbound proxy pointed at a closed port.
- **Fixtures:** no new committed fixtures.
  - The backend tests use P00's HALL-010 (120 frames at 24 fps, an Actor wearing a Coat, a Hall look reference, delivery 2304 × 960).
  - The browser journey builds its own HALL-010 through the ordinary routes: a drawn start draft, an Actor with a picture, a swinging knocker, an approved still and two takes whose 120 frames the page draws (delivery 1920 × 1080). The second take, the decoy, is drawn differently so that it is a different video.

**Decisions.** The plan left these open. They were made in this session without the artist and can be revisited.

1. **A shot pins the take its video follows.**
   - The choice is stored on the shot: mode, render job, video asset, content hash, binding, frame range and destination, plus its own revision and the time it was saved.
   - Migration `20261217-shot-video-choice-v32` adds the ten `Shots` columns after the usual pre-migration backup. Existing shots have no choice.
   - The choice travels with the shot in working packages. Package import remaps its job, asset and binding IDs and keeps the hash. A package made before V01 imports with no choice.
   - Saving the choice has its own revision, `VideoChoiceRevision`, and leaves the shot's version and `UpdatedAt` alone, so choosing a destination never makes a frozen packet or a review stale. A stale revision is refused with 409. Saving the same choice again changes nothing.
   - A guide follows its whole take: the range must be `[0, FrameCount)`. Trimming a guide is later work.
2. **Which take a plan or a prepared packet follows.** In this order:
   - a take named in the request;
   - else the pinned take;
   - else the newest finished take, but only for a shot with no pin. This keeps B09's behaviour for existing shots.

   A pinned take that is no longer a finished take, or whose video hash no longer matches, is refused with a direct remedy. The newest take is never put in its place.
3. **Destinations come from one registry.** A destination is a `VideoProfileV1`. It is either described by a generation adapter that implements `IVideoProfileSource`, or registered on its own. The plans, the panel and the save check read only that registry. No scene, shot or panel code names a destination.
   - **MiniMax H3 · follow this performance** is the profile of the existing `comfyui-h3-blockout-motion` adapter. It is local, takes four tagged pictures with the video last, and reads its guide on H3's 17k+5 grid.
   - **Meta Muse Video 2 · edit this performance** is a profile only: it plans, has no adapter, and cannot be prepared or dispatched. That is V01b. Its figures are planning assumptions taken from this goal and not checked with Meta in this offline session:
     - 1280 × 720 at 24 fps;
     - 4–30 s for the guide and for the output;
     - no seed;
     - 8 ¢ a second each way, as of 2026-12-17;
     - results kept 30 days, outside zero data retention.
   - **MiniMax H3 · from stills** is the real image-only route, `comfyui-h3-video`. For follow motion it is Unavailable, with the remedy "This destination accepts still images only, so it cannot follow a performance. Explore from a still is a separate action with its own brief."
4. **Planning is pure and local.**
   - `GET /api/shots/{id}/video-plans` reads the project database and the adapters' configuration only. It asks no provider anything and saves nothing.
   - It is scoped to the active project, the shot, the expected shot version and an owned render ID.
   - For each destination it returns Ready, Needs decision or Unavailable with a remedy.
   - Each plan carries the intent digest, which is the same for every destination, plus its own profile digest and plan digest.
5. **Preflight keeps its local check behind an explicit action.** P00 asked whether preflight may query a local provider. It may, but only as it does now:
   - H3's preflight asks the local ComfyUI read-only questions (`object_info`, `system_stats`) on the explicit Review, Check again and Generate actions, and only when the route is enabled.
   - It never contacts a remote service.
   - Opening the panel, reading plans, switching destinations and saving the choice ask nothing.
   - Preflight code is unchanged.
6. **The panel.** Following the performance replaces the engine list with a guide picker and a destination radiogroup, built entirely from the plans response.
   - A follow-capable destination shows what it receives, what goes as words, its native size, delivery conversion, exposure, cost, seed, unsupported controls, lost frames, and the decisions it would need.
   - An image-only destination shows its remedy and a separate **Explore from a still** action, which turns following off.
   - **Save choice** is explicit and saves only the take and the destination.
   - Prepare sends the take on screen (`guideRenderJobId`), so it never resolves to a different take.
   - Following is offered only when the follow-motion engine is enabled, as in B09.
7. **Existing packets and guards are unchanged.** Version 4 packets keep their readers. The follow-motion dispatch guard still refuses every other engine, including a destination registered only in a test.

**Tests.**
- `DirectedPerformanceV01VideoTests` (4):
  - One pinned take plans H3, Muse and the image-only destination, and the choice survives a decoy take, a restart, a working package and a legacy package.
  - A shot saved before V01 opens after the upgrade with no choice, and can pin one.
  - Two destinations registered only in the test appear in the plans; the image-only one is refused for follow motion.
  - A pinned take whose video changed, or that is no longer a finished take, is refused and never swapped for the newest.
- `DirectedPerformanceP00VideoTests` and `DirectedPerformanceP01PlaybackTests`: helpers made `internal` for reuse. No assertion changed.
- `unit/videoPlans.test.ts` (7): the panel's wording, the first destination shown, and when a choice counts as saved.
- `e2e/directed-performance-v01.spec.ts`, on desktop Chromium and iPad Pro 11 WebKit.
- `e2e/blockout-motion.spec.ts` (B09, B10): the follow-motion journey now stands in the `video-plans` response rather than B09's plan. It checks the destination radiogroup where it checked the single engine radio, and that the prepared request names the take. Its other assertions are unchanged.

**Commands** (from the repository root unless noted):
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~DirectedPerformanceV01"`
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore`
- `npm --prefix src/storyboard-studio-web run check`
- `npx playwright test directed-performance-v01.spec.ts blockout-motion.spec.ts`, from `src/storyboard-studio-web`
- `npx playwright test`, from `src/storyboard-studio-web`
- `.\scripts\public-release-audit.ps1`

**Results:**
- V01 backend tests: 4 of 4.
- Full backend project: 660 of 660 (P01's 656 plus V01's 4).
- `npm run check`: typecheck, lint, format and 204 of 204 unit tests.
- V01 and B09/B10 journeys: 8 of 8 (4 tests in each browser). The V01 journey took about 30 s per browser.
- Full browser suite (`npx playwright test`, both browsers): 292 passed and 8 skipped by design, the same eight as P01 (six desktop-only proofs on tablet, and model generation on both, which needs a test Python). None failed. That is P01's 298 tests plus the V01 journey in each browser.
- `scripts/public-release-audit.ps1`: passed, for tracked and untracked candidate files.
- Apart from Node type definitions, both changed specs type-check cleanly. The build adds no warning: `VideoPlanning.cs` had one (CA1826), fixed. The remaining CA1861 is in P01's test file.

| Check | Observed | Evidence and status |
| --- | --- | --- |
| One source, three plans | **H3:** Ready and local. Reads 107 of the 120 guide frames and renders 124, delivered as 120. Sends 4 tagged pictures with `<Video 1>` last; the Hall look goes as words. No charge.<br>**Muse:** Needs decision, planning only. 1280 × 720, follows all 120 frames, 120 out (5 s). Sends the guide first, then the look and one cast picture; Coat and Hall look go as words. 80 ¢. Its three decisions are to send the guide and 2 pictures to Meta, to fit 16:9 into 2304 × 960, and to spend $0.80.<br>**Image-only:** Unavailable, with its remedy.<br>All three share one intent digest, and both video plans carry the same guide hash. The profile and plan digests are all different. | D, with A in both browsers (at 1920 × 1080, Muse scales 1.5× with no aspect decision, so two decisions). Matches. |
| Switching destinations | Switching from H3 to Muse and back leaves the intent and each plan's digest unchanged. High quality changes only H3's plan. In the browser, every plans response read from the reviewed take had one intent digest, the reviewed hash on both video plans and three different plan digests, and reading wrote nothing. | D + A, both browsers. Only the destination's own plan changes. |
| Save and reopen | **Save choice** on Muse sent exactly one request, `PUT …/video-choice`. Closing and reopening the dialog, and reloading the page, both reopened following the pinned take on Muse, marked "Choice saved". The server holds revision 1: FollowPerformance, the reviewed take and hash, frames 0–120, Muse. On the server the choice also survives a restart. | A, both browsers; D with a real restart. Matches. |
| Pinned against newest | With no pin, the panel shows the newest take, the decoy, and says it is not pinned. The artist chose the older reviewed take and pinned it, and the decoy is a different video in both browsers. On the server, after a decoy take:<br>- plans still follow the pinned take, and the take list is newest first with its marks;<br>- B09's plan reports the pinned take;<br>- prepare without a named take freezes the pinned take;<br>- prepare naming the decoy freezes the decoy;<br>- an unknown take is refused with 400. | D + A. P00's finding is resolved. |
| Pinned take changed or gone | The pinned take's video hash is changed in the database: refused ("is not the one chosen for HALL-010"). The guide stays the pinned take, every plan is Unavailable and prepare is refused with 409. The pinned job is marked failed: refused ("no longer a finished blockout take"), with no guide and only the decoy listed, and prepare is refused. Naming the decoy still plans. Restoring the job restores the pin. | D. Matches; nothing is swapped. |
| Direct API refusals | Seven PUTs are refused:<br>- image-only destination: 400 "cannot follow a performance";<br>- Explore-from-a-still mode: 400;<br>- unregistered destination: 400;<br>- stale revision: 409;<br>- a video other than the one reviewed: 409;<br>- frames 0–107 only: 400;<br>- a take of another shot: 400.<br>A stale plan version gets 409 and a foreign render ID 404. A follow packet sent to the image-only route or to GPT Image is refused with 400 by the existing guard. In the browser, a PUT for the image-only route gets 400. | D + A. Matches. |
| Registry extensibility | Registered only in the test: a fictional image-only adapter and an offline profile at 30 fps on an 8k+1 grid, whole seconds and no seed. Both appear in order: H3, Muse, odd grid, H3 from stills, fictional. The odd grid plans 150 frames out and reads 145 of 150. It notes the re-encode from 24 to 30 fps and the conversion back to 24. The fictional destination is refused for follow motion in the API and in dispatch. In the browser, a fifth destination added to the server's answer renders, offers no Save choice and keeps Review disabled. Explore from a still turns following off and brings back the end frame and the engine list. No panel code changed for either. Neither is approved for submission. | D + A. Matches. |
| No uploads, no provider | Every HTTP client the server builds counted 0 attempts across the four tests; an attempt would have been refused and counted. In the browser, no request left the page's origin, the only write was the choice PUT, and the shot's jobs and manifests were unchanged. | D + A, both browsers. |
| Upgrade from before V01 | The database was put back to the pre-V01 schema: the ten columns dropped and the migration row removed. On reopen, one backup was written with its `.sha256`. The backup has no `Video%` columns and holds HALL-010. The shot reopens with no choice, its plans follow the newest take, and saving gives revision 1. | D + real persistence. Matches. |
| Packages | A working package exported and imported as a new project carries the choice with remapped job, asset and binding IDs and the same hash and destination, still pinned. A package stripped of the ten fields imports with no choice and follows the newest take. | D. Matches. |
| Keyboard and layout | Muse was chosen with focus and Enter. The panel does not scroll sideways in either browser. On tablet the destinations stack, with the remedy and Explore from a still readable. | A, both browsers. Screenshots were AI-read, not human-reviewed. |

**P00's findings, now.**
- The selector no longer follows the newest take when a take is pinned. The newest take is used only for a shot with no pin.
- H3 preflight still asks the local ComfyUI read-only questions, but only on explicit Review, Check again and Generate; planning asks nothing.

**Detection check.** Each defect below was introduced in the clone and the matching tests were run. The file was then restored and touched, so the next build saw the restore. Afterwards the focused backend run (V01, P00 video and B09; 41 tests), the unit file and both journeys passed.

| Defect introduced | Caught by |
| --- | --- |
| The pin is ignored, so the newest take is followed | The source test and the pinned-take test (2 of 41) |
| A pinned take whose video changed is followed anyway | The pinned-take test (1 of 41) |
| A pinned take that is gone falls back to the newest | The pinned-take test (1 of 41) |
| Prepare ignores the take it is sent and freezes the pinned one | The source test: preparing the decoy by name (1 of 41) |
| An image-only destination is saved for follow motion | The source test and the registry test (2 of 41). The first attempt's pattern also matched the planner's own image-only line, so it was not run. It was narrowed and run alone. |
| A stale choice overwrites a newer one | The source test (1 of 41) |
| A video other than the one reviewed is pinned | The source test (1 of 41) |
| Part of a take is pinned | The source test (1 of 41) |
| H3 is said to follow every guide frame, off its grid | The source test and the registry test (2 of 41) |
| Planning asks the local ComfyUI before answering | All four V01 tests: each counted an attempt (4 of 41) |
| Package import keeps the old take IDs | The source test (1 of 41) |
| The upgrade forgets the destination column | The upgrade test (1 of 41) |
| The last unread guide frame is miscounted | Unit wording test |
| The panel ignores the saved destination | Unit first-destination test |
| The panel opens on an image-only destination | Unit first-destination test. The first sweep missed it: the test fed destinations only in the server's order, where an image-only one is never first. Two cases with the image-only destination first were added, and it is caught. |
| A different take reads as the saved choice | Unit saved-choice test |
| Reopening does not restore the saved choice | V01 journey: following is not ticked when the dialog reopens |
| **Save choice** pins the newest take, not the one on screen | V01 journey: on reopen the guide is the decoy, not the take reviewed |
| An image-only destination offers **Save choice** | V01 journey: Save choice appears for H3 from stills |
| A planning-only destination can be prepared on the H3 engine | V01 journey: Review is enabled on Muse |
| Prepare does not name the take on screen | B09 journey: the prepared request lacks `guideRenderJobId` |

**Not done, and limits.**
- Muse is planning only. There is no adapter, credential slot, upload, owned job or probe; that is V01b. Its figures are this goal's assumptions, not checked with Meta.
- The fictional image-only adapter and the odd-grid profile exist only in tests. The image-only destination in the product is the real H3-from-stills route.
- In the guide picker, two takes of the same scene version differ only by short hash and their newest or pinned mark. A rendered time, or the take's version number, would help the artist find the take they reviewed.
- A guide always follows its whole take. Trimming is not built.
- **Explore from a still** turns following off and returns to the ordinary path. That path keeps the one motion brief field, so there is no separately saved exploration brief yet.
- H3's exposure line says the media stay on this computer. It assumes the configured ComfyUI is local and does not read the endpoint.
- The changed-video refusal was exercised by rewriting the asset's hash in the database. The product has no path that replaces a take's video.
- Saving a choice does not mark older frozen packets stale. Each packet names its own take, and Prepare freezes the take on screen.
- The browser journey's takes are drawn frames sent through the ordinary render route, not viewport captures. Capture is P01's.
- `scripts/verify.ps1` was not run: it restores and installs dependencies, which this offline session does not allow.
- No physical stylus or human review. The screenshots of the panel were AI-read. No provider, GPU or ComfyUI work.

**Checkpoint.** Local commits on `feat/directed-performance-v01`: `9495a94` (server and backend tests), `3ec2032` (panel, unit and browser tests) and this ledger with the handoff note. The checks above ran on exactly that code before it was committed. The branch is fetched into the checkout as a ref only. Nothing is pushed or merged.

**Recommendation (2026-12-17): V01a, unless G01 is authorized.** V01's exit evidence holds offline in both browsers.
- **G01** is next in the goal's rotation, but it needs the Reference Asset Compiler repository and an isolated Unreal sandbox, which need the artist's authorization.
- **V01a** is dependency-ready and Framewright-only. It builds directly on the pinned plan: local guide export, manual result import, and isolated H3 translation behind the plan.
- **P02** is also ready.

### P03-P04 · motion candidates

- Add **idle, approach, stop, look, reach, grip, release, step back and pivot** as parameterized action definitions backed by approved source clips or deliberately authored keys. Store source coverage, entry/exit pose, support foot, speed, target and allowed variations. A missing motion shows as unavailable.
- Pick a source using compatible rig, entry pose, foot phase, speed and heading. Start with explicit choice and a short foot-phase-aware overlap. Preserve contact intervals and event order. Never average a fixed hand away from its anchor. If a transition cannot meet the target, ask for another source or a revised path.
- Use RAC's calibrated native basis (UE-local centimetres, Z up, xyzw) and browser GLB (+Y up, metres). Verify a signed asymmetrical pose, orientation and 1 m travel against both consumers. Each boundary converts once. Root translation, facing and pelvis articulation have explicit, separate owners.
- Reuse the [RAC workflow runner](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/scripts/anim/animation_pipeline.py), [motion operations](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/src/reference_asset_compiler/animation_motion.py) and [contact tools](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/ANIMATION_CONTACT_TOOLS.md). Some retiming is explicitly refused for event, transition or root tracks. Do not force it by stripping metadata. Complex props, coupled contacts, facial performance and cloth may require a deliberate Blender polish pass.
- Add a narrow, version-negotiated operation to [CompilerGateway](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/CompilerGateway.cs) and the owned job queue. Verify content hashes, skeleton, names, sample rate, units, motion semantics and receipts. Missing compiler or unknown operation means unavailable. Send IDs and validated parameters from the browser. Resolve paths inside the trusted local service. Keep native files and raw path-bearing recipes local.
- Use isolated output directories per attempt. Persist the external job identity before polling. On restart, reconcile the same attempt. Deduplicate result delivery, retain stale work for review and never auto-promote it. A server crash with uncertain submission must not cause blind resubmission.

### V01 and V02 · final picture and sound

- For every provider, freeze the source revision, any derivative and the relationship between source time, generated time and delivery time. The delivery contract must survive a provider removal. Show an unavailable model as unavailable for new work while previously imported media remain playable.

- [BlockoutMotionService](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/BlockoutMotion.cs) currently chooses the newest completed scene render. Pin the reviewed source job, binding, asset, hash and range explicitly. The existing take label affects seed and does not select that job. Flag revised dependencies at preflight and dispatch. Include source, conditioning version, expected and measured frame counts and derived hash in cache keys and lineage. Preserve the original bytes.
- Keep the approved scene still gate across new paths. Only in the H3 adapter, `<Picture 1>` is the finished start draft. Preserve up to three ordered cast/wardrobe pictures after it, with overflow shown as text. `<Video 1>` gives movement and camera guidance. Verify these in the graph, in the frozen packet and after promotion. Keep existing packets readable. Use explicit versioned changes for any new graph.
- Check [generation preflight](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/GenerationPreflightService.cs), [dispatch](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/GenerationOrchestrator.cs) and [Max promotion](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/StudioRepository.cs) together. Compare at delivered size, inspect facial identity, gaze, fingers, contact, wardrobe, occlusion and unwanted camera drift. A high-resolution encode cannot restore detail that was missing at generation.
- Keep [film review exports](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/FilmExportService.cs) available with their visible fallbacks. For [production delivery](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/ProductionExportService.cs), verify each legacy approved Max asset or its separately approved new source type, frame count, original project rate, Rec.709 conversion, no accidental black/held frames, cut continuity, dialogue, effects and sync. Test at least one full playback with final sound. Voice-conditioned generation still requires D5.
- If a provider repeatedly loses a hard contact, use an explicitly selected deterministic hero render through Blender or [Sequencer and Movie Render Queue](https://dev.epicgames.com/documentation/unreal-engine/movie-render-pipeline-in-unreal-engine). Start with a test plate. Pin lens, sensor, camera transforms, assets, lighting, exposure and frame handles. Validate the color transform before encoding. Native final delivery needs a new reviewed production source with equivalent integrity gates. Never mark an external render as H3 Max to bypass existing checks.

### G02 · playable animation

- Keep [ShippingService](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/src/StoryboardStudio.Api/Services/ShippingService.cs) and v1 shipments intact. Add an opt-in, separately versioned motion manifest and explicit consumer. Use the compiler's target-specific FBX and full-precision event/curve metadata for Unreal, with GLB for portable preview. Preserve the native authority. Do not reconstruct skeletal data from a rendered take.
- Consumer validates the schema, package-relative paths, hashes, rig, clip identity, axes and units in a staging area. On reimport, skip identical hashes, create a versioned candidate for changes and refuse unrelated replacements. Verify the package after reload. Resolve file paths within the package. No private paths or credentials leave the workstation.
- Locomotion starts in place with controller-owned movement. For a deliberate root-driven montage, transfer movement once to the engine, with bounded warping to an approach point. Use hand IK for final contact. Release IK and prop attachment on every exit, including cancellation. Track actual collision and capsule travel during blending. Keep audio/FX events separate and fire them once.
- Check [RACAnimation](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/integrations/unreal/RACAnimation/README.md) only on supported ACharacter rigs with calibrated chains, probes and planted-foot curves. Compare enabled/disabled on flat ground, slopes and stairs. Track the weighted boot surface alongside ankle height. Profile a single hero and a representative crowd against the game's measured frame budget. Test reduced detail, lost targets and changing frame rate. [UE verification](https://github.com/raydeStar/reference-asset-compiler/blob/1db6b775991680ae6bba2a6949f4aead72270de4/docs/UE5_VALIDATION.md) includes a fresh reload, map check and cook.

## 8. What earns approval

Set an approved visual reference for each action before tuning. Watch the shot once at normal speed with sound muted. Describe the decision the character made. Watch again from the side and rear, then review the gameplay camera and the final cut with sound. Use frame stepping only after the first impression. A timing graph cannot tell whether a character looks afraid.

### Provisional review thresholds

These are starting alarms for the pilot. Calibrate them against a good take, the actual rig dimensions, target hardware and artistic intent. They are neither universal industry specifications nor evidence of achieved quality.

| Area | Inspect | First alarm or release condition |
| --- | --- | --- |
| Playback | World landmarks on the known step fixture at 0, 1, 2 s and seek boundaries | More than 1 mm positional difference across evaluators after unit conversion. Reject doubled travel, incorrect endpoint or an unsupported interpolation silently changing the source. |
| Grounding and grip | Mark support intervals. Measure palm relative to the handle and sole relative to the support surface over the full interval. Allow authored rolling or sliding explicitly. | Flag tangential drift above 10 mm or penetration above 5 mm. Measure peak and duration, then inspect wrist and knee motion. A pinned wrist with a floating palm fails. |
| Story and performance | Silhouette, center of mass, foot pressure, shoulder lead, gaze, reaction delay, follow-through and ease into the final pose | Human review must see intention, interruption and retreat in the unlit pass. An intentional pause can be still. Add movement only for a reason. |
| Generated picture | Compare at native and delivery sizes against the approved motion. Inspect contact, anatomy, costume, face, occlusion, camera, final hold and adjacent shots. | Flag visible events more than two frames from the approved 24 fps beat. Require exact locked editorial cues. A missing event, identity swap or changed action fails regardless of score. Occluded contact is unverified. |
| Play | Repeated inputs, cancellation before grip, during contact and after release, slopes, frame drops, camera changes, blend and collision traces | Events fire exactly once on the right crossing or are deliberately suppressed by cancellation. Flag a missed simulation tick, stuck IK, double travel, snap, slide or unresponsive exit. Compare p95 CPU/GPU times, memory and input latency against the same level and target budget. |
| Master | Native source, expected length, decoded timestamps and color, black or duplicate frames, clean edits, dialogue, score, ambience and effects | Review the entire delivered sequence. Preserve the dry mix. A change in grading, sound or source requires a fresh check of the affected delivery. |

**Where to fix a miss**

- The rough performance already feels wrong. Check the acting reference, pose and spacing. Move the weight transfer or the interruption by a few frames and compare. A cleanup pass alone cannot make an indecisive gesture read.
- The source is good, but only the viewport slips. Inspect time mapping, bind pose, root extraction and coordinate transforms. Reproduce on the 60 cm fixture first.
- The rendered guide is good, but the returned video opens the door. Reject that take. Try the same source with one modified instruction or profile. If exact contact is essential, route that shot to a native render or composite. Keep the approved animation.
- The exported animation looks right until the controller takes over. Inspect the capsule, blend state, movement owner and exit policy. Keep the good source and correct runtime behavior.

**Where the last quality work goes.** Budget a deliberate polish pass for hand shapes, eye focus, brows and blinks, compression before contact, costume and hair settling, and the silhouette under the final lens. Check skin deformation, lighting, materials, cloth intersections, temporal ghosting and motion blur in the target renderer. Author the sound against contact frames. Use close-up and gameplay detail levels intentionally. Better models cannot repair a missing facial rig or an unsuitable camera. Hire or schedule animator review of the first three benchmark scenes before scaling production.

### Save decisions, including rejections

Keep one row per revision, output and attempt. Attach the actual private evidence to project-local storage. The ledger in Git should contain sanitized identifiers and results only.

| Case / revision | Output / profile / build | Evidence IDs and input hash | First bad frame or tick | Verdict, reason and reviewer | One change for the next attempt | Time, spend and retakes |
| --- | --- | --- | --- | --- | --- | --- |
| HALL-010 / r1 | Motion | Pending | — | Unreviewed | — | — |
| HALL-010 / r1 | Picture / H3 | Pending | — | Unreviewed | — | — |
| HALL-010 / r1 | Picture / Muse Video 2 | Pending | — | Unreviewed | — | — |
| HALL-010 / r1 | Game / cooked build | Pending | — | Unreviewed | — | — |

Measure accepted seconds per hour, cleanup minutes per accepted second, cost per accepted second, first-pass approvals and failure category. Keep every attempt in the denominator for approval rate. Calculate accepted duration from unique delivered seconds. If nothing passes, report the total effort and zero approved seconds. Never average motion, picture and gameplay into one passing score.

### Verification for implementation

Use `NOT_STARTED`, `IN_PROGRESS`, `CONTRACT_VERIFIED`, `VERIFIED` or `BLOCKED` for each milestone. Separate deterministic tests, real app and persistence, actual host, authorized live jobs, human review and packaged recovery. Record exact commits, tool versions, fixture hashes, device and reviewer. A simulated provider proves request handling only. Preserve old project fixtures and test backup, upgrade, restart, export/import, stale work, deduplication and recovery.

Use isolated data and the current checkout's [verification guidance](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/AGENTS.md). Extend [adapter tests](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/tests/StoryboardStudio.Api.Tests/GenerationAdapterContractTests.cs), [job lease tests](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/tests/StoryboardStudio.Api.Tests/GenerationJobLeaseServiceTests.cs), [motion tests](https://github.com/raydeStar/framewright/blob/802883f62ed5c735fb8f67a37a0cd524c4de0f12/tests/StoryboardStudio.Api.Tests/BlockoutMotionTests.cs) and the existing browser journeys. Add a test matrix covering 3 s, 5 s, fractional seconds, wrong canvas or rotation, unavailable credentials, omitted required role, disallowed cloud use, profile drift, timeout before and after job ID persistence, duplicate return, policy failure, missing old asset, manual reimport and a project change during dispatch.

**P00 runs only the relevant offline subset.** Inspect the local test names, scripts and browser test server startup first. Build with already restored packages. Use `dotnet test --no-restore` with the relevant project and filter. Use installed browser dependencies with network access disabled except the isolated local application. Skip any script that would download components, reach an external service or change production files. Record missing prerequisites and continue with other checks.

The broader commands below are examples for future Windows release verification. Add the new test names to the filter. Run the full gate before claiming a release candidate.

```powershell
dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --filter "FullyQualifiedName~SceneMotionApiTests|FullyQualifiedName~SceneRenderApiTests|FullyQualifiedName~BlockoutMotionTests|FullyQualifiedName~GenerationAdapterContractTests|FullyQualifiedName~AnimationExportApiTests|FullyQualifiedName~ShippingApiTests"
npm --prefix src/storyboard-studio-web run check
npm --prefix src/storyboard-studio-web run build
npm --prefix src/storyboard-studio-web run test:e2e -- scenes.spec.ts blockout-motion.spec.ts ship-to-game.spec.ts
.\scripts\verify.ps1
```

Require ordinary keyboard, pointer and tablet workflows, Chromium and iPad WebKit evidence, manual review without an agent, and a separate actual-host check for assisted features. For rollout, enable new routes individually. Rollback disables new submissions and preserves historical reads, approved output and the original H3 path. Restore a pre-upgrade backup only into an isolated copy when verifying recovery.

## 9. First implementation handoff

Attach this file to a local coding session in Framewright. The prompt below also works if the checkout already has an earlier copy of the goal. Keep any local changes and existing evidence.

```text
Work in my local raydeStar/framewright checkout. Implement P00 only. Build and run the focused offline tests in this session. Give 3D playback, video and gameplay equal weight.

Read AGENTS.md, CONTRIBUTING.md and docs/goals/directed-performance.md. If the goal is missing, put the attached directed-performance.md there. If it exists, keep that copy and its history. Use the attachment as context. In the existing goal, update only the section 7 ledger. Check branch guidance, local changes and current code first. Preserve unrelated work.

Why this matters
In Skychasers, the bridge camera orbits while the runners slow in midair. Near 3.2 seconds, both runners hold very similar poses in the gray guide and the finished shot. An animator suggested keeping staging precise while directing more body movement in words. Treat that as a hypothesis. The exact bridge generation settings are unknown. We need a reusable skeletal performance even if a video model improves the acting. The plan contains the relevant review notes. No tweet, clip or live generation is needed.

1. 3D playback
Use the existing 60 cm Step forward fixture. Compare actual browser and motion-sample API results for Hold and Offset at 0, 1 and 2 seconds, just before/on/after the loop seam and at an exact interior STEP key. Use a separate STEP fixture if needed. Compare instance travel, local root and world landmarks. Report the first mismatch with units and measured values.

2. Video
Freeze HALL-010 once, 120 frames at 24 fps. Exercise saved selection and current H3 guards. Keep profile expectations outside the creative brief. Use offline cases for MiniMax H3, Meta Muse Video 2 and an image-only model. Assert the same source identity. Check that H3 reads 107 of 120 guide frames and all 124 after holding the final image for four extra frames. Both deliveries stay at 120. Verify the $0.80 Muse estimate at the plan’s rate, no audio sent, explicit image-only refusal and zero attempted provider calls or uploads. Separate current behavior from proposed fixtures.

3. Gameplay simulation
Replay grip, knock, release and rear foot plant at frames 42, 48, 60 and 82. Check first crossings, repeated samples and cancellation before grip, during contact and after release. Verify each active grip is cleared once, with no duplicate events or stuck grips. Label the results as simulation.

Limit edits to tests, fixtures and the goal ledger. Preserve production behavior. Stay offline. No downloads, credentials, external services, other repo changes, shipping or push. Leave the A/B/C acting experiment for later. If a dependency is missing, record the blocker and continue independent checks.

Update section 7 with observed results, simulated expectations and untested cases separately. Report changed files, commands, results, first divergences and the next milestone you recommend. Stop after P00.
```

**Evidence boundary.** The original proposal combined repository inspection, decoded fixture values, published specifications and example data. The Skychasers review adds observations from the supplied edit and a hypothesis about animation direction. All P00 results start pending. Nothing here establishes a particular bridge prompt, local model identity, live comparison, approval of a generated take or successful game build.
