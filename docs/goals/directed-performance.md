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
| V01a · Framewright | V01 | Add local guide export and manual result import. Implement isolated H3 translation and diagnostics behind the new plan. | Reimport, stale take rejection, historical packet regression tests and offline coverage checks. Live H3 experiments recorded separately. | `CONTRACT_VERIFIED` 2026-12-17 · a shot exports its pinned guide as a hashed folder for an outside tool and imports the returned take against its return ID; probed facts, same-bytes dedupe, stale exports refuse returns; the HALL-010 version 4 follow packet is a golden regression and H3 diagnostics run offline. See [V01a results](#v01a-results--guide-export-returned-takes-and-h3-diagnostics). No live H3 experiment or human evidence. |
| V01b · Framewright | V01 | Add the gated Meta adapter, server-side credential slot, explicit upload approval, owned jobs, probe and recovery. | Mock the entire protocol first. Confirm one authorized 5 s reference edit separately. Reopen the exact take. | `CONTRACT_VERIFIED` 2026-12-17 · Meta Muse Video 2 behind two switches (off by default) and a server-side DPAPI key slot; the frozen packet carries no seed or local paths; every file, the estimate and the notices are shown before an explicit Upload and generate; owned jobs persist each stage and a restart reconnects instead of resubmitting; takes import muted, unpromoted and stale-aware. The whole protocol runs against a loopback stand-in. Live 5 s edit: not required. The artist decided on 2026-12-18 that no Meta or other paid-provider test is needed, because the route is judged by the provider-neutral contract. Meta's endpoints, price and limits remain this goal's unverified assumptions, so the route stays off by default. See [V01b results](#v01b-results--meta-muse-video-2-on-a-mocked-protocol). **Provider-neutral since 2026-12-18:** the hosted route is one destination-neutral runner with Meta as its first destination; a test-only destination passes the whole flow with Meta unregistered. See [V01b follow-up](#v01b-follow-up--one-hosted-route-for-any-destination). |
| G01 · RAC / isolated UE | P00 | Establish one cleared baseline using existing RAC authoring and an Unreal sandbox. | Existing clip, root and event traces compared after reload. Capture turn and cancel failures. | `CONTRACT_VERIFIED` 2026-12-17 · in RAC (`feat/directed-performance-g01`): one CC0 clip set traced through native authoring, reopened GLB and FBX, and an isolated Unreal 5.8.4 sandbox after a fresh reload; every pose within 1 mm (worst 0.263 mm). Captured failures: no root motion in Unreal (fixed on the P04 RAC branch), a reference pose taken from Idle_Loop frame 0 (open), events only as sync markers, a takeoff marker one tick late. Turn and cancel are a labelled simulation. See [G01 results](#g01-results--consumer-baseline). No cooked, rendered or human evidence. |
| P02 · Framewright | P01 | Add Performance to the scene. Save and reopen a one-clip track, events, handle anchor, independent cast and locks. | Change one beat, undo, refuse a stale write and restore from a working package. | `CONTRACT_VERIFIED` 2026-12-17 · an actor's clip becomes a performance (`framewright.performance/1`, migration v33): one clip span, named beats, a held handle contact pinned to a prop and its model, an independent cast and five locks, written only by Save as immutable revisions. A beat change and its undo are new revisions. A stale write is refused, and a replayed one is answered once. Locks guard both the performance and the scene. It survives restart, upgrade and a working package, and works by hand in both browsers. All 53 deliberate defects were caught. See [P02 results](#p02-results--an-actors-performance-saved-as-revisions). No human or live evidence. |
| P03 · RAC first | P02 contract, G01 rig | Produce one bounded interaction candidate and a versioned receipt. Include explicit target calibration, contact intervals and source-to-output event times. | Corrected and baseline clips, reopened GLB/FBX, measured contact and unchanged mesh/bind evidence. Unreachable anchors fail clearly. | `CONTRACT_VERIFIED` 2026-12-17 · in RAC (`feat/directed-performance-p03`): stage `interaction-candidate` holds HALL-010's left palm on the door handle from grip to release; drift 311.5 mm and penetration 19.5 mm (baseline, fails) fall to 0.039 mm and 0.042 mm, about the same in the reopened GLB and FBX; only the arm chain changes and mesh and bind are unchanged; an unreachable anchor is refused with distances. See [P03 results](#p03-results--one-interaction-candidate). No human evidence. |
| P04 · Framewright | P02, proven P03 interface | Queue the compiler job, validate and compare its result. Add action spans, match transitions and support a small reusable action library. | Manual HALL-010 playback, rejection and one local correction survive restart. Approved clips remain immutable. | `CONTRACT_VERIFIED` 2026-12-18 · RAC (`feat/directed-performance-p04`, then `feat/directed-performance-sequence`): stage `animation-recipe` makes an inspected recipe from a licensed library. Stage `animation-sequence` assembles a checked plan of one to four spans into one clip from frame 0; it crossfades every overlap bone by bone, keeps the library skeleton exactly, measures every hand-over (pose gap, velocity jump, foot slide, root and heading) and refuses one beyond tolerance by name. The assembled clip chains into `interaction-candidate` unchanged. Framewright (migration v36; no migration for assembly): a nine-action library from cleared sources; one to four spans whose transitions are checked and named; owned compiler attempts frozen before dispatch and reconciled after a restart without resubmitting; receipts validated and compared, including the sequence receipt; final approve or reject; one local correction; and Use in performance as one transaction. When the compiler offers `animation-sequence`, an attempt compiles the whole plan, the panel shows each measured hand-over beside the contact numbers, and a used clip plays from frame 0 with every beat on its own frame. Without the stage, an attempt compiles the contact span as before and says why. Through Framewright's own gateway, the real compiler (Blender on the CPU) assembles HALL-010 into a 76-frame clip (Idle → Reach, frames 27–30: pose gap 6.5 / 10.0 cm, velocity jump 61.5 cm/s against the sources' 37.5, feet slide ≤ 0.0003 cm). The library clip drifts 311.5 mm with 19.4 mm penetration (fails); the candidate holds at 0.068 / 0.085 mm. The compiler refuses an anchor 150 cm out in its own words. **Use of the real candidate succeeds**: the skeleton is identical (RAC `2a9e9cc`), and grip, knock and release play on frames 42, 48 and 60. The manual journey passes on desktop and tablet with a stand-in compiler, as does the opt-in fallback journey. Defects caught for assembly: 63 of 63 in RAC, 29 of 29 on the server (one equivalent mutant recorded) and 5 of 5 in the browser; the first P04 pass caught 21 of 21 server and 4 of 4 browser defects. See [P04 results, RAC side](#p04-results-rac-side--an-inspected-recipe-from-a-licensed-library), [Framewright side](#p04-results-framewright-side--motion-candidates-from-a-cleared-library) and [continuous performance](#p04-results-continuous-performance--one-assembled-clip-from-the-whole-plan). No human evidence: nobody has watched an assembled clip. |
| V02 · Framewright | P04, V01a, V01b | Compare H3 and Muse on the same guide. Verify reviewed production sources, preserve Max and cut LOOK-030 with the wide shot. | Event and appearance comparisons at source and final resolution. Human picture and sound review, then final export. | `BLOCKED` 2026-12-18 · not started. By the artist's decision of 2026-12-18 the comparison is provider-neutral: any two destinations on one pinned guide, for example local H3 and any other tool's take returned through V01a's export and import (LTX, Veo, Muse or another). No paid provider is required. Each exit item still needs something only a safe GPU or the artist can give. In order: (1) an approved candidate in use: the engineering is done (P04's continuous performance uses a real assembled candidate through Framewright's gateway), and it waits on the artist approving a candidate; (2) generated takes on the pinned guide, which wait on (1); the NVIDIA driver that bluescreened this workstation twice (610.88) was replaced by 621.47 on 2026-12-18, so the GPU itself is no longer the blocker; (3) the artist's picture and sound review before the final export. It builds on V01's pinned guide and plans, V01a's export, import and H3 diagnostics, and V01b's mocked hosted route. The event and appearance comparison is left until two real takes exist: section 7 does not advance a dependent live path on a fixture result. |
| G02 · Framewright / game | P04, G01 | Export a versioned motion package, import in a sandbox and test controlled movement, warping and interruption. | Correct skeleton, curve and event round trip. Cooked playtest at target rates, performance trace and human verdict. | `CONTRACT_VERIFIED` 2026-12-18 · Both halves are contract-verified, the chain is proven end to end, and the cooked playtest holds 30, 60 and 120 Hz with every event on its tick. **Game side:** a versioned motion package (`framewright.motion-package/1`) round-trips into Unreal 5.8.4 after a fresh reload with an exact skeleton; the reference pose is within 0.018 mm of the authored rest; Roll_RM's 499.143 cm is extracted as root motion, with 0 left in the pose; events and curves are exact. Headless engine tests pass at 30, 60 and 120 Hz for controlled movement, warping, hand IK on the contact, interruption and release, and events firing once. A CPU-only cook succeeds (RAC `2a9e9cc`…`8008ec0`). **Framewright side:** an artist exports an approved P04 candidate from the Scene inspector's "Game-engine package" panel, without an assistant (migration v38). RAC's `motion-package` stage (`b39f63a`) builds the folder; Framewright verifies it file by file and records it as an immutable, versioned, project-scoped export that survives restart. The same choices return the same package; a changed choice makes the next revision. The artist downloads a zip; the browser is never told a server path. Through the real chain, RAC's own consumer accepts both exported revisions, and a headless (`-nullrhi`) Unreal import takes revision 1 as new and revision 2 as a candidate beside it, then passes a fresh-process verify. `ShippingService` and v1 shipments are unchanged. **With the continuous performance:** against one compiler offering both new stages (RAC `c556544`), an assembled HALL-010 candidate is packaged with its beats on the performance's own times (7/4, 2 and 5/2 s) and RAC's consumer verifies both revisions. **Cooked, rendered:** the assembled package imports headless (r1 new, r2 a candidate beside it, verified in a fresh process) and a cooked Development build plays it at a fixed 30, 60 and 120 Hz with 0 late frames and 8 of 8 scenarios matching the reference firing rule at every rate, with frame and GPU times and Unreal Insights traces recorded (RAC `5d3b485`). **Not done:** the artist's verdict on the motion (a launcher is ready); Insights tracing makes the cooked 5.8.4 game exit 777003, so the trace and the clean-exit run are separate runs of the same build; no assistant (MCP/WebMCP) tool for the export. See [the cooked playtest](#g02-cooked-playtest--the-assembled-package-at-fixed-rates). See [game side](#g02-results-game-side--a-motion-package-in-an-unreal-sandbox) and [Framewright side](#g02-results-framewright-side--exporting-a-motion-package). |
| P05 · Framewright | P04 | Add context-bound proposals for a selected actor and range. Show preserved locks and changed spans. | Real host and manual paths produce equivalent saved state. Reject and reconnect without losing work. | `CONTRACT_VERIFIED` 2026-12-17 · context-bound proposals for one actor and one frame range (migration v37): staged by hand, by server MCP or by browser WebMCP through one service, bound to the scene version, revision and payload hash they read, refused by name when they reach outside their range, touch a lock or come from a stale context. The diff shows changed beats, contacts and spans, before and after, and the locks kept. Only the artist applies (one revision through the ordinary save, idempotent, stale → 409 and marked stale) or rejects (nothing written). Manual and assisted applies of the same change store the same hash. Proposals survive reload, restart, upgrade and a working package, and a page without WebMCP reviews and applies them. 26 of 26 deliberate defects caught. See [P05 results](#p05-results--proposals-for-one-actor-and-range). **Actual-host check: not run** (no real MCP or WebMCP host; only an in-process JSON-RPC test client and a labelled `document.modelContext` shim), so the exit criterion's "real host" half stays open. No human or live evidence. |
| P06 · All owners | V02, G02, P05 | Repeat TURN-020 and LOOK-030 across the three outputs. Add a second proportionally different compatible rig. | Independent decisions in every applicable column. Recovery and packaging checks pass. List blocked capabilities. | `BLOCKED` 2026-12-18 · depends on V02 (blocked), G02 (contract-verified; the artist's verdict on the motion is open) and P05 (actual-host check not run). TURN-020 and LOOK-030 need the artist's decision in every column, which no agent can record. The second, proportionally different compatible rig is not started: it needs a cleared rig on disk and RAC's skeleton fixes from G02 first. Blocked capabilities so far: generated takes (they wait on an approved candidate; the GPU driver was updated to 621.47), the artist's verdict on the cooked playtest (built and passing; G02 is CONTRACT_VERIFIED), an actual MCP or WebMCP host (none configured), and human picture, sound and motion review. |

**Order for one developer.** Take P00 first. Rotate through P01, V01 and G01 before building the larger UI. Try the manual return in V01a and Meta in V01b on existing sources while P02-P04 connect the motion tooling. Keep the two provider increments independent. Alternate V02 and G02 against the very same candidate. Split cross-repository work into separately reviewed changes. P05 is optional for a manual pilot. No release inherits a pass from another column.

**Artist decision, 2026-12-18.** No Meta or other paid-provider test is needed. Video destinations should be interchangeable (H3, LTX, Muse Video, Veo or another): each is a registered profile and, where it can be sent from the app, an adapter, and the shot, the performance and the guide do not change between them. The aim of this goal is to overhaul how animation is made: single clips for game characters, and continuous animation across a shot for video. Where the ledger said a live Meta edit was blocked, it is now not required. As built, planning (`IVideoProfileSource`) and the manual guide export and import (V01a) are provider-neutral. The hosted send route (V01b's `MuseVideoService` and its `muse-video` routes) is still Meta-shaped, and must be generalized before a second hosted destination is added.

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

### V01a results · guide export, returned takes and H3 diagnostics

Recorded on 17 December 2026.

**Run record (2026-12-17).**
- **Code tested:** branch `feat/directed-performance-v01a`, cut from `feat/directed-performance-v01` (`88f3a89`) in the same plain clone: `c6992ce` (server), `c1b6044` (panel), `f6a6f71` (a download regression test the sweep asked for) and `6d1f036` (the B09 journey). The artist's checkout and its uncommitted edits were not touched.
- **Tools and isolation:** as for V01 (.NET 10.0.203, Node 22.15.0, Playwright 1.64.1, the workstation's FFmpeg for the journey's takes and probes). Backend tests use isolated data roots and count every HTTP client the server builds; the journey runs its own server on port 5180.
- **Fixtures:** `fixtures/video/hall-010-follow-packet-v4.json`, HALL-010's version 4 follow packet with local IDs replaced by `id-N`, and its README. The journey's "returned" take is the decoy take's real encoded bytes under another name.

**Decisions.** The plan left these open. They were made in this session without the artist and can be revisited.

1. **Exports and returns get their own records.** More than 50 places read a generation manifest's JSON, so a returned take is not dressed up as a generation job or a manifest.
   - `VideoGuideExports` holds the frozen folder:
     - return ID, shot and the shot version it was exported at
     - the guide take, its video, hash and binding
     - rate, frames, the typed destination and direction
     - the file list with hashes, and the manifest with its hash
   - `VideoTakeImports` holds each returned take: its export, library asset, hash, attempt, typed tool and settings, and the size, rate, frames and length the probe read.
   - Migration `20261217-video-guide-exports-v34` adds both tables after the usual pre-migration backup. Existing shots have none.
2. **The folder.**
   - `guide/<shot>-guide.mp4` is the pinned take byte for byte. It stays silent, as it was rendered.
   - `stills/01-start-frame.png` is the start frame, followed by each cast member who has a picture.
   - `direction.txt` holds the artist's direction in plain words, with no H3 tags, plus the cast lines and the guide's length.
   - `timing.csv` lists every frame: frame, seconds, timecode.
   - `README.txt` says how to return a take.
   - `manifest.json` (format `framewright-guide-export`, version 1) lists every file's role, bytes and SHA-256, and the return ID.
   - The zip is rebuilt from the frozen record on each download, with fixed entry times. Every download is byte-identical.
   - A file whose library copy changed is refused (409), not served.
3. **Which guide and start frame.** Export resolves the guide exactly as preparing H3 does: the named take, else the pinned take, else the newest for an unpinned shot. A grey blockout still is refused as the start frame, so the folder never carries the stand-in as the look.
4. **When a return is refused.** An export stops taking returns, with the reason shown on its row, when any of these happens:
   - the shot's version changed;
   - the take is no longer a finished take;
   - the take's video hash changed;
   - the shot now pins a different take.

   Exporting again is the remedy. Nothing is repaired silently.
5. **What an import proves, and what it does not.**
   - Size, rate, frame count and length come from probing the file. The name, the claimed type and the typed settings are not trusted for these.
   - The tool and settings are kept as typed and labelled unverified.
   - The same bytes against the same return are the same attempt and are not stored twice. New bytes are the next attempt.
   - An import is never current or approved. This milestone does not promote it; that is review work for V02.
6. **Return IDs survive a copy.** A working package carries both tables. The copy gives each record a new local ID but keeps the return ID, so a take made from a folder exported before the copy can come back to the copy.
7. **H3 translation stays in the H3 adapter.** "Behind the new plan" means a packet is now frozen only from the plan the artist reviewed:
   - Preparing may send the reviewed H3 plan's digest.
   - The server plans again and refuses with 409 when the digest differs.
   - The panel always sends it.

   Version 4 packets are unchanged. A golden fixture, `fixtures/video/hall-010-follow-packet-v4.json`, holds HALL-010's packet as V01 wrote it. A test compares a freshly prepared packet against it.
8. **H3 diagnostics are read-only and offline.** `GET /api/shots/{id}/video-manifests/{manifestId}/h3-diagnostics` reads a frozen follow packet and reports eight checks:
   - its hash;
   - its version;
   - its engine;
   - the frames H3 reads, recomputed on H3's 17k+5 grid;
   - whether every input is still in the library at its hash;
   - the guide take;
   - the prompt's tags;
   - the local workflow file (hash, placeholders and visual slots).

   It also says how many frames holding the last image would add for a full read: four for HALL-010. It makes no derivative and no new packet, and asks ComfyUI nothing.

**Tests.**
- `DirectedPerformanceV01aGuideExchangeTests` (4):
  - A guide exports as a hashed folder, downloads byte-identically, and a take returns against it once without becoming current (duplicate, non-video, missing header, unknown return ID).
  - A return against a guide that changed is refused and the export says why: new shot version, re-pin and pin back, changed hash, failed take, another shot's return ID. A download is refused when the library records another hash, and when the stored bytes changed under the same hash.
  - Exports and returns travel in a working package with their return ID; the copy serves an identical zip and takes a return; an old database upgrades with a backup.
  - H3 diagnostics read a frozen packet offline, a stale plan digest is refused with no new manifest, and a freshly prepared packet equals the version 4 golden fixture. A changed input hash and a changed version are reported.
- `unit/videoPlans.test.ts` (+4): return ID, returned take, export and diagnostics wording.
- `e2e/directed-performance-v01a.spec.ts`, on desktop Chromium and iPad Pro 11 WebKit: pin, export for "Studio X", download and read the zip's entries, import with typed settings, import the same file again, re-pin and see the stale reason with no Import, a direct late return refused with 409, reload and reopen. The shot's video and jobs are unchanged and no request left the computer.
- `e2e/blockout-motion.spec.ts` (B09): expects `planDigest` in the prepared body, and stands in the diagnostics response to check the dialog's summary line.
- The HALL-010 journey helpers moved to `e2e/directedPerformanceHall.ts`; the V01 journey imports them unchanged.

**Results:**
- V01a backend tests: 4 of 4. Full backend project at `c1b6044`: 664 of 664 (V01's 660 plus V01a's 4).
- `npm run check`: typecheck, lint, format and 208 of 208 unit tests.
- V01a journey: 2 of 2 (about 35 s per browser).
- Full browser suite at `c1b6044` (both browsers): 288 passed, 8 skipped by design, 6 failed. Two were real: B09 expected the old prepared body and saw a 404 for diagnostics of its stand-in manifest; fixed in `6d1f036`, and B09 then passed 6 of 6. The other four passed alone on rerun: the P01 capture sweep (desktop), two paint-sections tests (tablet, a strict-mode name match) and a WebKit `assets/events` access-control console line. They ran while other helpers ran Blender and their own suites on this machine; recorded as load-sensitive, not as passes of the full run.
- `scripts/public-release-audit.ps1`: passed for tracked and untracked candidate files.

**Detection check.** Each defect was introduced in the clone and the matching tests run; the file was then restored and touched.

| Defect introduced | Caught by |
| --- | --- |
| A return after the shot moved on is accepted | Stale-return test |
| A return against a changed guide video is accepted | Stale-return test |
| A return after the shot was re-pinned is accepted | Stale-return test |
| The import never checks whether the export is stale | Stale-return test |
| The same file again becomes a second attempt | Export-and-return test |
| A download serves a file that no longer matches its hash | Stale-return test. The first sweep missed it: no test changed a file after export. The two download refusals were added (`f6a6f71`) and it is caught. |
| The timing sheet counts seconds from frame 1 | Export-and-return test (`82,3.4167,00:03:10`) |
| A take import is accepted without the local header | Export-and-return test (403) |
| Preparing ignores the reviewed plan digest | Diagnostics test (409, no new manifest) |
| The H3 packet wording drifts from version 4 | Diagnostics test (golden fixture) and B09's prompt test |
| Diagnostics report no hold for a full read | Diagnostics test |
| A package copy gives the export a new return ID | Package test |
| The upgrade never creates the export tables | Package-and-upgrade test |
| A return ID shows nine characters | Unit return-ID and export tests |
| A fractional rate is rounded away | Unit returned-take test |
| A failed H3 check reads as passed | Unit diagnostics test |
| A new pin does not refresh the exports | V01a journey: the row stays not stale after re-pinning |
| A stale export still offers Import take | V01a journey |
| A duplicate reads as a new attempt | V01a journey |
| The export ignores the start frame chosen in the dialog | V01a journey: the export is refused for the grey still. The first sweep's version of this case and the previous one did not compile, so they "failed" at build; both were rewritten to compile and are caught by assertions. |

**Not done, and limits.**
- No live H3 experiment was run: the NVIDIA driver on this workstation (610.88) bluescreened it twice, and live generation needs the artist's authorization. The four-frame hold is reported, not tried.
- The returned take in the journey is a Framewright take under another name, not a real outside tool's output. A real tool's file at another size or rate is covered by the probe notes in the backend test only.
- A returned take cannot yet be promoted, compared or cut; that is V02.
- Diagnostics read the local workflow file named in configuration; they do not ask ComfyUI which graph it would actually run.
- `scripts/verify.ps1` was not run: it restores and installs dependencies, which this offline session does not allow. No physical stylus or human review; the screenshots were AI-read.

### V01b results · Meta Muse Video 2 on a mocked protocol

Recorded on 17 December 2026.

Status: **CONTRACT_VERIFIED** (every mocked contract passes). Live 5 s edit: **not run, and not required** (artist decision, 2026-12-18; see the decision under the section 7 table).

- Branch: `feat/directed-performance-v01b`, rebased onto V01a `6d1f036`.
- Commits: `856512a` (server + backend tests), `cb9dcd4` (web + browser journey). Tested revision: `cb9dcd4`.
- Clone: `scratchpad\v01b`. Environment: Windows 11, .NET 10.0.203, Node 22.15.0, Playwright 1.64.1, FFmpeg/ffprobe N-118380 on PATH.
- Offline throughout: `HTTP(S)_PROXY=http://127.0.0.1:9`. No request reached Meta, ComfyUI, a GPU or a paid API. No key was requested, entered or read from the user's stores.
- The Meta protocol, model name, limits, price and 30-day expiry are **planning assumptions dated 2026-12-17, not revalidated** with Meta.

#### Design decisions

1. **Gate.** Two separate switches. `Integrations:Meta:MuseVideoEnabled` is saved with the generation settings, off by default. The key lives in its own DPAPI slot.
   - The adapter is `PlanningOnly` unless both are present. While it is planning only, the V01 plan stays `NeedsDecision`, `CanPrepare=false`, and the remedy names what is missing.
   - Prepare is refused with a 409. Nothing falls back silently.
2. **Credential slot.** `<DataRoot>/credentials/meta.dpapi`, with Windows CurrentUser DPAPI and its own entropy. It sits beside the OpenAI slot, which is untouched.
   - The routes are `GET`/`PUT`/`DELETE /api/integrations/meta/credential`. They are trusted-local only, and writes need `X-Storyboard-Studio: 1`.
   - Only `CredentialStatus` is ever returned.
   - The remote-file binding uses an opaque slot id: a hash of the envelope, never the key.
   - The end-user id is `fw-` plus 32 hex characters, stored once per install in `credentials/meta-end-user.txt`.
   - Backups include only the database and assets, so the credentials folder is outside them.
3. **Endpoint policy.** The default is `https://api.meta.ai/`, and only configuration can change it. Plain `http` is accepted only for loopback, and a non-Meta host needs `AllowCustomEndpoint`. A project can never supply the URL.
   - The e2e launcher pins the endpoint to the loopback stand-in on `127.0.0.1:5185`, so no journey can reach Meta.
4. **Frozen packet.** A new `museVideo` manifest section. `followBlockout` stays v4, byte for byte, and the V01a golden test is green.
   - Fixed settings: model `muse-video-2.0`, duration 5, ratio 16:9, resolution 720p.
   - Inputs:
     - `@Video1` is the pinned guide. It is conformed into a new 1280×720, 24 fps library copy when the take differs; the take itself is never changed.
     - `@Image1` is the look (the start frame).
     - `@Image2` is the first cast picture.
   - The artist writes plain words only: `@Video1`-style and `<Picture n>` tags are refused. The tags are compiled in, and each tag must map to exactly one input.
   - The packet has no seed, no H3 tags and no local paths. Each input carries its asset id and SHA-256.
   - The estimate is 80¢, kept apart from the usage Meta reports.
   - The plan digest is checked: a changed plan returns 409.
5. **Probe before upload.** The guide must be an MP4 (`ftyp`), 4–30 s, unrotated (ffprobe `side_data rotation`), and pass the existing probe for 1280×720, 24 fps and the frame count. Anything else gets a clear refusal before anything is frozen.
6. **Consent.**
   - `GET /api/manifests/{id}/hosted-consent` lists every file: role, tag, the name it is sent under (`guide.mp4`, `look.png`, `cast.png`), library name, bytes and SHA-256.
   - It also gives the total, the estimate with its date, and the notices: Meta keeps the uploads, results expire after 30 days, the route is outside zero data retention, the editing copy is muted, there is no seed, the details are planning assumptions, and a repeat attempt is charged again.
   - The consent digest covers all of it.
   - `POST …/hosted-generate` is the only way to dispatch. It needs the trusted-local header, the manifest hash and the consent digest.
   - The approval record is written in the same save as the job and its run record.
   - The ordinary `/dispatch` route always refuses Muse packets. A stale or used approval is refused.
   - No WebMCP or MCP tool can call it. The only caller is the dialog's Upload and generate button.
7. **Owned jobs.** This reuses the orchestrator and `IGenerationAdapter`/`IRecoverableGenerationAdapter`. A ledger persists each stage:
   1. Remote file ids per project and key slot, reused only inside one project and one slot within 24 h.
   2. A submission-started mark.
   3. The video id, recorded via `ReportSubmittedAsync`, before polling starts.
   - Recovery: a restart resumes the owned id. A submission that started without an id fails as "may have received … did not send it again".
   - Polling: every 10–20 s (20 ms+ only for loopback). It honours `Retry-After` and 429s, and shows Meta's status as given.
   - Download: the take must be H.264 MP4, unrotated, and pass the probe for size, fps and frames. The original is archived unchanged, and the editing copy is stream-copied with no audio.
   - Import: the take is content-addressed, so duplicates are deduplicated. The job completes **without promotion**: the shot, its version, current asset and approval are untouched.
   - A result for an older shot version is flagged stale, never applied.
8. **UI.**
   - Production setup has a Meta Muse Video 2 card: the switch, a masked "Meta key" field, and Save/Remove Meta key. The labels avoid the OpenAI card's "API key" and "Save encrypted".
   - In the video panel, Muse becomes preparable when the gate is on.
   - Review shows the consent, then "Upload and generate".
   - The shot panel lists its Muse attempts: state, Meta's status, a muted take labelled "not current · not approved", and a link to the original. They reopen exactly after a reload.
   - Muse is excluded from ordinary engines and from the shot's promotable takes.
9. **Migration** `20261217-hosted-video-jobs-v35` runs after v34. It takes a pre-migration backup and adds three tables, each with a project query filter.

#### Evidence

| Check | Result | Artefact |
| --- | --- | --- |
| V01b backend (mocked protocol, 23 cases incl. 13-mode failure theory) | 23/23 pass | `backend-focused-final.txt` |
| Directed-performance backend (P00, P01, V01, V01a incl. golden, V01b) | 68/68 pass | `backend-focused-final.txt` |
| Full backend suite after rebase and clean (`--no-incremental`) rebuild | 687/687 pass | `backend-full-final.txt`, `clean-rebuild.txt` |
| `npm run check` (typecheck, lint, format, 213 unit incl. 5 V01b) | pass | `npm-check.txt` |
| E2E V01b journey, desktop Chromium + iPad WebKit, port 5184, stand-in 5185 | 2/2 pass (and again after the button rename) | `e2e-final.txt`, `e2e-rerun.txt` |
| E2E V01 and V01a journeys, both browsers | 4/4 pass | `e2e-final.txt` |
| E2E follow-motion journey (`blockout-motion.spec.ts`, needs 6d1f036) | 6/6 pass on rerun; 2 failed first (see below) | `e2e-final.txt`, `e2e-rerun.txt` |
| E2E setup-touching journeys: cutout, new-angle, first-run, 3 studio setup journeys | 34 + 6 pass | `e2e-rerun.txt` |
| Sabotage sweep: 14 backend + 3 web breaks | 17/17 CAUGHT | `sabotage/`, `sabotage-run.txt`, `sabotage-gate-rerun.txt`, `web-sabotage.json` |
| Public release audit on `cb9dcd4` | pass | `release-audit.txt` |

What the mocked protocol proves (backend `StandIn` handler, which counts every request):

- **Ordering.** The attachments and tags are in order: the guide, then the look, then the cast picture.
- **Body.** The keys are in order: model, duration, ratio, resolution, reference_videos, reference_images, prompt, user. The body has no seed and no paths.
- **Credentials.** The bearer comes from the slot, and the user id is the opaque install id.
- **Before approval.** Nothing is sent.
- **Failure modes.** Each is reported as Meta gave it, with no import and no resubmission: 401 on upload, create and poll; 429 waited out; 5xx and timeout-after-send fail as ambiguous; expired, failed, cancelled and rejected statuses; a malformed body; a non-MP4, VP9 or rotated download.
- **Restarts.** A restart mid-poll resumes without a second create. A restart mid-submission fails without resending.
- **Uploads.** They are never reused across projects or keys.
- **Results.** Duplicate content is deduplicated. A stale result does not overwrite newer work.
- **Migration.** It has a backup.
- **Key exposure.** The key is in no API response, package, manifest, audit event, job, or hosted table.

The browser journey proves the following against a Node stand-in, with real FFmpeg conform, probe and mute, in both browsers:

- The switch and key are set through the UI, and the key field clears after saving.
- The consent lists 3 files with their sent and library names, the estimate and the notices.
- Before approval, `/dispatch` returns 409, H3 dispatch returns 400, a wrong digest returns 409, and a request without the header returns 403. Zero stand-in calls are made.
- After approval, the stand-in receives exactly 3 uploads, 1 create, at least 3 polls and 1 download.
- After a reload mid-poll, the same job and status are shown and nothing is sent again.
- The take returns muted, and the shot's current asset, version, stage and approval are unchanged.
- After a second reload, the take reopens identically.
- The generated key is in no page or API text response. The asset event stream is excluded because it never ends.

Regression found and fixed in the run:
- In both browsers, `blockout-motion.spec.ts:260` hit a strict-mode violation. The Meta card's "Save Meta key" button also matched `generation-settings` `/^Save/`, a selector that cutout and new-angle use too.
- The button was renamed "Encrypt and store Meta key" in the web commit. blockout-motion, cutout, new-angle, first-run, V01b and the three studio setup journeys then passed in both browsers.
- None of the load flakes the coordinator named reappeared.

#### Sabotage sweep

Each break was applied to the rebased server source (`856512a`'s code), built (no case passed on a build failure; every build succeeded), and run against the named test. The file was then restored byte for byte with its mtime. A clean rebuild and the full 687-test restored run followed. The server code did not change after the sweep; only the test gained the off-with-key case, and the gate break was rerun against it. The web breaks ran the unit file directly.

| Break | Named test | Verdict | Why it failed |
| --- | --- | --- | --- |
| Route Ready with a key while switched off | `MuseStaysPlanningOnly…` | CAUGHT (2nd run) | `Assert.False` on the plan's CanPrepare (line 97). The first run **MISSED**: the test never saved a key while the switch was off. The case was added, then the break was rerun. |
| Credential status echoes the key | `MuseStaysPlanningOnly…` | CAUGHT | `AssertKeyNowhere`: the PUT credential response contained the key. |
| Orchestrator dispatches Muse without approval | `PreparingFreezes…WithoutApproval` | CAUGHT | Dispatch went past the gate and returned 500 instead of the 409 refusal. |
| Upload and generate accepts a mismatched consent digest | `UploadAndGenerateNeedsTheExactConsent…` | CAUGHT | Expected 409; got 202 with a queued job. |
| Muse packet keeps the H3 seed | `PreparingFreezes…` | CAUGHT | `Assert.False`: the packet still had `videoSeed`. |
| Pictures sent out of tag order | `UploadAndGenerate…` | CAUGHT | `reference_images` file ids were out of order. |
| Restart forgets the owned id and resubmits | `ARestartMidPoll…` | CAUGHT | Phase and error text differ: a fresh submission instead of a reconnect. |
| Interrupted submission sent again | `ARestartMidPoll…` | CAUGHT | Expected the "may have received … not sent again" failure. |
| Editing copy keeps Meta's sound | `UploadAndGenerate…` | CAUGHT | Editing bytes still carry `+audio`, not `-muted`. |
| Remote file reused across projects and keys | `UploadsAreNeverReusedAcrossProjectsOrKeys` | CAUGHT | The upload count differs: a file was reused. |
| Rotated guide accepted | `PreparingFreezes…` | CAUGHT | Expected a refusal; got 200 with a prepared manifest. |
| Finished Muse take promoted onto the shot | `UploadAndGenerate…` | CAUGHT | Shot version went 3 → 4. |
| Plain-http non-loopback endpoint accepted | `TheEndpointIsMetasOverHttps…` | CAUGHT | `Assert.Null`: the policy returned an endpoint. |
| v35 migration without a backup | `AnExistingDatabaseGainsTheHostedTablesAfterABackup` | CAUGHT | No `schema-backups` directory. |
| Web: Muse listed as an ordinary engine | unit `the hosted follow engine is never an ordinary video engine…` | CAUGHT | `deepEqual` engine ids. |
| Web: Muse take offered as the shot's promotable take | unit `a Muse take never becomes the shot video…` | CAUGHT | `deepEqual` take ids. |
| Web: planning-only Muse offers Follow | unit `follow is offered for H3 switched on, or for Muse only when it can actually send` | CAUGHT | `equal` false/true. |

#### Limits and not done

- **The live 5 s Muse edit is BLOCKED and was not run.** It needs a key the user enters and their explicit authorization for a paid upload. No key was requested, Meta was not called, and the user's credential stores were not read.
- **The protocol is assumed.** Endpoints, fields (`file_id` objects, `purpose`, `user`), status words, usage shape, price, limits and retention are planning assumptions dated 2026-12-17, not checked against Meta's documentation or service.
- **Working packages.** A package carries Muse jobs as history but not their hosted runs, approvals or remote file ids. Those belong to the project and key that made them, so a copied project shows its takes without Meta's status or the archived original.
- **Upload reuse.** Reuse is limited to one project, one key slot and 24 hours. A remote file Meta expired sooner would surface as Meta's own error on create; it is not retried with a re-upload.
- **Promotion.** A Muse take is reviewed beside the shot. Promoting it to the shot's current video, or to Max, is deliberately not offered here.
- **Physical checks.** No physical stylus or human visual acceptance was run. The screenshots in `test-results` are AI-inspected only.
- **Docs and goal ledger.** No docs were edited in the branch; this ledger lives in scratch for the coordinator to fold into the goal ledger.

### V01b follow-up · one hosted route for any destination

Recorded on 18 December 2026, after the artist's decision that video
destinations should be interchangeable ("h3, ltx, muse video, google veo ...
it should all be kinda same same"). Built in its own session and clone
(`feat/hosted-video-neutral`, `bd545c1` server and backend tests, `7d6b387`
web and the V01b journey, from `f29e0bf`), then merged into the integration
branch. Offline throughout: no credentials, provider, ComfyUI or GPU.

**What changed.**
- A hosted destination is an `IHostedVideoDestination`: its profile, its
  wording, whether it is ready, its own tags and prompt, which video ids it
  owns, and a session that uploads, submits, polls and fetches. It is
  registered with `AddHostedVideoDestination<T>()`.
- One shared runner, `HostedVideoAdapter<T>`, keeps every V01b guard for every
  destination: approval bound to the reviewed digest; owned jobs that save each
  stage; a restart reconnects without resending; a send with no answer fails as
  "may have received it" rather than being resent; a size limit on downloads;
  takes imported muted, unpromoted and stale-aware.
- Routes take the profile id: `POST /api/shots/{id}/hosted-video/{profileId}`
  and `GET /api/shots/{id}/hosted-takes`. The older `/muse-video` and
  `/muse-takes` routes still work, for Meta only.
- New packets are saved under `hostedVideo`; V01b's `museVideo` packets are
  still read as hosted.
- Meta Muse Video 2 is the first destination, still off by default, with its
  encrypted key slot. No new provider was added.
- The panel is now "Hosted takes", names each take's destination, and decides
  what is hosted from the engine list rather than Meta's id.

**The seam proof.** A test-only destination, with Meta not registered at all,
goes through plan, prepare, consent, approve, submit, a restart mid-poll,
reconnect without resending, and a muted, unpromoted import
(`DirectedPerformanceHostedSeamTests`).

| Check (on `7d6b387`) | Result |
| --- | --- |
| Full backend suite | 732 passed, 1 skipped (P04's opt-in real compiler). A first run had 21 failures from the session's own offline proxy blocking 127.0.0.1; with `NO_PROXY` set they pass |
| V01, V01a and V01b backend tests | 31 of 31, with mechanical edits only; the new seam tests 4 of 4 |
| `npm run check` | pass, 227 unit tests |
| Release build `--warnaserror` | 0 errors |
| Release audit | passed |
| V01, V01a and V01b journeys, desktop and iPad | 6 of 6. Desktop V01 failed once on a page reload while it looked for the Follow box, then passed 4 of 4 |
| Sabotage | 15 of 15 caught. Two were missed at first (a hosted engine accepting an ordinary packet, and the runner's own approval check); in both the approval check still stopped any upload, and seam tests now pin each one |

The checks after the merge are in [Integration branch checks](#integration-branch-checks--18-december-2026)
and in the merge record below it. Not proven: any real destination. Meta, LTX,
Veo or another hosted tool still needs its own adapter, its terms and the
artist's go-ahead for a live call; the manual export and import of V01a remains
the no-adapter route for any of them.

### P02 results · an actor's performance, saved as revisions

Recorded on 17 December 2026.

**Run record (2026-12-17).**
- **Code tested:** branch `feat/directed-performance-p02`, cut from `feat/directed-performance-v01` (`88f3a89`) in its own plain clone, so V01a/V01b work in the V01 clone was not touched. The artist's checkout and its uncommitted edits on `feat/blockout-to-frame` were not touched. The commits are named in the checkpoint below.
- **Tools, packages and isolation:** as for V01 (.NET 10.0.203, Node 22.15.0, Playwright 1.64.1). `node_modules` is the real checkout's, through a junction; nothing was installed, restored online or downloaded. Every browser run used its own server on port 5182 and its own temporary data root. No credential, provider, GPU or ComfyUI queue was touched, and every outbound proxy pointed at a closed port.
- **Fixtures:** no new committed fixtures. Both the backend tests and the browser journey build HALL-010 through the ordinary routes from the committed `rigged-figure.glb` and `clip-arm-raise.glb`: an actor, "Hall actor", plays "Step forward" (0–2 s, Hold, scene motion), and a door is a 0.9 × 2.0 × 0.05 m box stand-in at (0.6, 0, 0.8). The performance is the goal's beats at 24 fps over 120 frames: grip 42, knock 48, release 60, rear foot plant 82, and the right hand on the handle at (−0.35, 1.0, 0.03) in the door's own space from frame 42 to 60, within 10 mm.

**Decisions.** The goal left these open. They were made in this session without the artist and can be revisited.

1. **A performance belongs to one actor instance in one scene.** `ScenePerformances` holds the stable performance ID, the project, scene and actor instance, the head revision number and the head revision's ID. It is unique per (scene, instance). `ScenePerformanceRevisions` holds each immutable revision: number, parent, the revision an undo restored, kind (Save or Undo), origin, the payload and its SHA-256, the provenance hash it had where it was made, the change lines, the scene version it was saved against, the actor's model asset (its model revision) and the idempotency key. Both tables are filtered to the active project. Migration `20261217-scene-performance-v33` creates them after the usual pre-migration backup.
2. **The payload is versioned and validated: `framewright.performance/1`.** Rate (1–120 fps; a new performance starts at the project's rate) and length (1–2400 frames); exactly one clip span in this build; up to 64 named beats (1–60 characters, unique ignoring case, within the length); up to 8 contacts (right or left hand or foot, a prop instance and the model it was pinned to, a finite local target within 100 m, a frame interval inside the length, a tolerance of more than 0 and at most 100 mm; one effector never holds two contacts at once); the cast (identity mode, character and appearance references, held to the same rules as a stand-in's cast in the scene, and each reference must exist in the project); five locks; and a note of up to 600 characters. The server stores it in one normal form: beats by frame, contacts by start, targets rounded to 6 decimals. The hash is of that form.
3. **The actor's clip binding stays its only motion source.** The one span must equal the actor's saved binding (clip, trim, speed, loop, root motion and motion version) and cover the whole performance from frame 0. Nothing plays from the performance, so a saved performance changes no pixel of playback, capture or the blocking description. The beats, contact and cast are intent for P03/P04 and the shot to read. A performance is offered only for an actor with a clip; a stand-in or a rigid part gets none.
4. **An actor with no performance opens as a read-only projection of its clip.** Revision 0, source "Clip binding", one span over the clip's own length at the project's rate, a unique person with no references, and no locks. Reading writes nothing. Legacy scenes need no change and still play exactly as before.
5. **Writes are explicit, versioned and idempotent.** Save and Undo each carry the scene version and the performance revision they were made on, plus an idempotency key that is unique per project. A stale scene version or revision is refused with 409 and nothing is written. The same key with the same change returns what the first call wrote. The same key with a different change is refused with 409. Saving an unchanged payload is refused with 400 ("Nothing has changed"), so no empty revision is written. A lost race loses with 409.
6. **Undo is a new revision.** It writes the content of the head's parent as revision N+1, kind Undo, with the revision it restored and change lines that say what moved back. Undoing again steps further back; the first revision cannot be undone. Nothing already written changes.
7. **Locks are independent and come off only in a revision of their own.** Timing (rate, length, span and beats), contact windows, prop anchors (effector, prop, pinned model, target), camera and casting. A save that changes a value locked in the head is refused, including one that unlocks and changes it at once. Undo is held to the same rule. Three locks reach into the scene: a locked camera cannot move; a timing-locked actor's clip cannot change; an anchor-locked prop cannot be removed or pinned to another model. An actor whose performance holds any lock cannot be removed from the scene, so no lock is released without a revision that says so.
8. **Anchors are pinned to the prop's model.** A contact stores the prop instance and the asset the scene held for it (null for a stand-in). Re-pinning an unlocked prop is allowed and leaves a finding ("chosen on another revision … Choose the point again"); the next save is refused until the point is chosen again. A removed prop leaves a finding too. The cast is stored on the performance, so replacing the stand-in model does not change who the actor is.
9. **Packages.** The working package keeps schema 5 and carries both tables. Import remaps performance, revision, scene, instance and asset IDs, re-validates each payload, recomputes each hash for the new IDs and keeps the original as provenance (`SourcePayloadHash`). It refuses a package whose performance does not point at its own newest revision, or whose payload is not `framewright.performance/1`. A package from before P02 imports with no performances. An actor or prop removed from the scene after a revision named it stays a dangling reference, on a new ID, rather than refusing the project.
10. **Usage.** An asset counts as used by a performance when any revision names it: the clip, the actor's model or a prop's model.
11. **One service for every caller.** `ScenePerformanceService` owns validation, project scope, versions, keys, locks, history and audit (`ScenePerformanceSaved`, `ScenePerformanceUndone`). The HTTP routes pass origin `Manual`. A Director Mode proposal (P05) calls the same `SaveAsync` and `UndoAsync` with its own origin.
12. **The panel.** For the selected actor with a clip, the Motion inspector gains **Performance**: the clip track with a held-contact bar and beat pins (keyboard: arrow keys move a focused pin a frame, Shift ten; pins alternate three rows so close beats stay apart and touch-sized on tablet), the timing sheet, the held contact, the cast, the five locks and a note. Save is disabled while the scene has unsaved changes or the draft has a problem the panel can already name. A refused save is shown with **Reopen the newest revision**, which replaces the draft. A draft survives a refresh only while its revision is still the newest. The panel follows the scene as last saved, so an actor whose clip is not saved yet says "Save the scene first" instead of asking the server about an instance it does not have. An unsaved draft waits while other objects are selected; if a newer revision arrives meanwhile, the draft is set aside with a message rather than laid over it or dropped silently; and opening or starting another scene asks first ("Discard the unsaved performance?"), as it already did for unsaved scene changes. Undo names the revision it restores. History lists each revision's change lines.

**Tests.**
- `DirectedPerformanceP02PerformanceTests` (7):
  - A clip opens as a projection; a save changes no motion-evaluation byte or scene version; a racing pair gives one 200 and one 409.
  - One beat changes and is undone as new revisions; stale revision, stale scene, unchanged save, replayed and reused keys; nothing to undo past revision 1.
  - Locks refuse changes in the performance and in the scene; unlock alone; undo chain; re-pinned prop finding; anchor chosen again.
  - Contradictions refused with nothing written; cast references; another project can neither read nor write, and both tables are scoped.
  - An old database upgrades with a backup; a performance survives restart.
  - A working package restores performance and history on new IDs; usage; provenance; it keeps working in the copy; a legacy package; orphan head, stale head and foreign schema refused; deleting the copies deletes their rows only.
  - A removed prop and actor keep their history; a camera lock keeps the actor in the scene; the emptied project still restores.
- `unit/performance.test.ts` (7): span from binding, normal form, beat editing and clamping, pin positions and rows, contacts and stale anchors, problems named before Save, locks and status.
- `e2e/directed-performance-p02.spec.ts`, one journey on desktop Chromium and iPad Pro 11 WebKit (taps on the tablet). HALL-010 is built through the ordinary routes. Then, by hand in the panel:
  - start a performance, set 120 frames, enter the four beats on the timing sheet, hold the door handle from 42 to 60 and write a note; the pins must not overlap, must be at least 36 px tall on the tablet and must stay in frame order;
  - Save revision 1, then reload and reopen it;
  - an unsaved change waits while the door is selected, and opening a new scene asks first;
  - move the knock two frames with the arrow keys (revision 2), then Undo (revision 3, the same hash as revision 1);
  - another window saves revision 4; this page's save is refused, and Reopen shows revision 4;
  - a draft waiting while the door is selected is set aside, with a message, when revision 5 arrives; so is a draft being edited when the scene is saved (scene version 3) after revision 6 arrived;
  - Lock timing (revision 7); the timing controls hold still; a scene save that retimes the clip is refused, and the panel keeps showing the saved clip;
  - export and import the project: the copy opens at revision 7 with its lock, its history and the door's new ID, while the original's ID is not found in the copy.

**Commands** (from the repository root unless noted):
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~DirectedPerformanceP02"`
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore`
- `npm --prefix src/storyboard-studio-web run check`
- `npx playwright test directed-performance-p02.spec.ts`, from `src/storyboard-studio-web`, with `STUDIO_E2E_PORT=5182`
- `npx playwright test`, from `src/storyboard-studio-web`, with `STUDIO_E2E_PORT=5182`
- `.\scripts\public-release-audit.ps1`

**Results** (all on the committed code, `6f1606c`, after the sabotage sweeps and a clean rebuild):
- `DirectedPerformanceP02PerformanceTests`: 7 of 7 passed.
- Full backend project: 667 of 667 passed, in 2 min 47 s; V01 ended at 660.
- `npm --prefix src/storyboard-studio-web run check`: exit 0. Typecheck, lint and format are clean, and 211 of 211 unit tests passed; the 7 new ones run in the same command.
- The P02 journey: passed in both browsers (`e2e-p02-run6.log`: 12.9 s on desktop, 22.8 s on the tablet), and again in the full suite.
- The full browser suite on port 5182 (`e2e-full-run2.log`, 302 tests, 28.1 min): 293 passed, 8 skipped (the same live-only skips as V01) and 1 failed. The P02 journey passed in both browsers here too.
  - The failure was the tablet run of `scene-setup.spec.ts:421`: WebKit reported a background `/api/webmcp/proposals` request, cancelled during a navigation, as an "access control checks" console error. That test uses no clip, so the performance panel never mounts. It passed 3 of 3 times when rerun on the P02 code (`e2e-flake-recheck.log`). On the V01 base (`88f3a89`, exported to scratch, same port and settings) it failed 3 of 5 with the same message (`e2e-flake-base-v01.log`). The failure predates P02.
  - The tablet music player (`library-review.spec.ts:205`) has the same kind of failure: five library requests cancelled together. It failed once in the first full run and once in 3 reruns on P02. On the V01 base it failed 1 of 8 with the same five requests (`e2e-music-base-v01.log`), so it predates P02 too.
  - The first full run (`run1/e2e-full-run1.log`, on code before the last fixes) also failed three scene journeys in both browsers, on 404s from the panel reading unsaved instances. That is a P02 defect, fixed (see below); all six passed afterwards (`e2e-p02-run5.log`) and in the final run.
- Release audit: passed for tracked and untracked candidate files.
- Evidence is in `scratchpad\p02-evidence\`:
  - logs: `backend-*.log`, `web-check-run4.log`, `e2e-p02-run6.log`, `e2e-full-run2.log`, `audit-run1.log`, `clean-rebuild.log`;
  - the sweeps: `sabotage-*.json`, with each case's full output in `sabotage-*-cases\`;
  - screenshots: `p02-*-{desktop,tablet}.png`, plus `-track` variants.

**Defects found and fixed before the commits.**
- **Lock removal (server):** a performance with only a camera, casting or contact lock let its actor be removed from the scene, stranding the lock. Any lock now blocks removal.
- **Dangling IDs (server):** a working package whose actor or prop had been removed after a revision named it was refused on import. It now imports, with the reference dangling on a new ID.
- **Stale reopen (panel):** Reopen after a refused save laid the old draft over the newer revision. It now replaces the draft.
- **Unsaved instances (panel):** the panel asked the server about instances the scene had not saved yet. Three existing scene journeys failed on the 404s that produced. The panel now reads the scene as last saved.
- **Stretched page (tablet):** the timing sheet's hidden "Remove" header sat outside the inspector's clipping, which made the page 827–1164 px taller than the screen. Scrolling to the track then pushed the whole studio, tab bar and all, off the top of the tablet screen. The panel is now positioned, and the journey checks the page height.
- **Lost drafts (panel):** selecting another object lost an unsaved draft, and a newer revision replaced one without a word. The draft is now kept, or set aside with a message, and leaving the scene asks first.
- **Test gaps:** the first server sweep found two defects no test caught, a stale undo and a reused key carrying different content. Both are now covered.
- **A false catch in the harness:** four browser sabotage cases did not compile, so the web server never started, yet the harness counted them as caught. The harness now treats a server that never started as not built, and the four cases were rewritten to compile and rerun.

| Exit check (goal row and section 5) | Evidence | Result |
| --- | --- | --- |
| A one-clip track saves and reopens, with beats, the handle anchor, an independent cast and locks | Backend 1, 2 and 6; journey: save, reload, reopen | Pass |
| A legacy single-clip scene opens as a read-only one-span projection, writes nothing and plays exactly as before | Backend 1: motion-evaluation bytes and the scene version are unchanged, no rows | Pass |
| Change one beat | Backend 2; journey: knock 48 → 50 with the arrow keys, change line "Knock: frame 48 → 50." | Pass |
| Undo, as a new revision without rewriting history | Backend 2 and 3 (undo chain, nothing to undo past revision 1); journey: revision 3 has revision 1's hash | Pass |
| Refuse a stale write | Backend 2 (stale revision and scene, for both save and undo; a racing pair gives one 200 and one 409); journey: refused at revision 4, then Reopen | Pass |
| Idempotency keys | Backend 2: a replay answers once; a key reused for another change is refused | Pass |
| Locks for contact windows, prop anchors, camera, timing and casting | Backend 3 (in the performance and in the scene) and 7 (removal); journey: timing lock in the panel and the scene | Pass |
| At most one motion source per instance | Backend 4: a span that is not the binding is refused; one performance per (scene, instance) | Pass |
| Pre-migration backup, upgrade and restart | Backend 5 | Pass |
| Restore from a working package, with project import ID remapping | Backend 6 and 7 (including a removed actor or prop); journey: the copy opens at revision 7 | Pass |
| Project isolation | Backend 4: another project can neither read nor write it; both tables are filtered | Pass |
| Asset usage accounting | Backend 6 | Pass |
| One application service for every caller (P05 later) | `ScenePerformanceService.SaveAsync` and `UndoAsync`, each taking an origin | Built; P05 not built |
| Manual UI: keyboard and touch, desktop Chromium and iPad WebKit | Journey in both browsers: taps on the tablet, arrow keys on a pin, pins at least 36 px, no overlap, no page stretch | Pass |
| Physical stylus, human visual review | not run | Not done |

**Detection check.** Each new guard was broken on purpose, one at a time, and its own tests were run: the server tests filtered to P02, the web unit tests, or the browser journey on desktop. Each original was restored with its time stamp refreshed. Every reason below was read from the case's full output. All 53 cases were caught, the restored code passed in each group, and a clean rebuild followed.
- **Server, 34 cases** (the second sweep, after two survivors in the first led to new tests).
- **Web, 8 cases.**
- **Browser, 11 cases** (the second sweep, after four cases in the first did not compile; see above).

| Group | Deliberate defect | Result | Failing test(s) |
| --- | --- | --- | --- |
| server | a save on a stale revision is accepted | caught | beat and undo, projection |
| server | a save on a stale scene version is accepted | caught | beat and undo |
| server | an undo on a stale revision is accepted | caught | beat and undo |
| server | an undo on a stale scene version is accepted | caught | beat and undo |
| server | a retried save is not replayed | caught | beat and undo |
| server | a reused key replays a different change | caught | beat and undo |
| server | undo of an undo redoes instead of stepping back | caught | beat and undo, locks |
| server | an unchanged save writes a revision | caught | beat and undo |
| server | a timing lock is ignored in the performance | caught | locks |
| server | a contact-window lock is ignored | caught | locks |
| server | a prop-anchor lock is ignored | caught | locks |
| server | a casting lock is ignored | caught | locks |
| server | a camera lock does not guard the scene | caught | locks |
| server | a timing lock lets the scene retime the clip | caught | locks |
| server | a locked actor can be removed from the scene | caught | locks, removal |
| server | a camera-only lock lets the actor be removed, stranding the lock | caught | removal |
| server | an import refuses a package whose prop was removed | caught | removal |
| server | an import refuses a package whose actor was removed | caught | removal |
| server | an anchor lock lets the scene re-pin the prop | caught | locks |
| server | a span that is not the clip binding is accepted | caught | contradictions |
| server | a contact may hold the actor itself | caught | contradictions |
| server | an anchor chosen on another prop revision is accepted | caught | contradictions, locks |
| server | one hand may hold two places at once | caught | contradictions |
| server | the upgrade forgets the performance tables | caught | upgrade |
| server | the upgrade takes no backup | caught | upgrade |
| server | project isolation is dropped for performances | caught | contradictions, removal |
| server | project isolation is dropped for revisions | caught | contradictions, removal |
| server | the package leaves revisions out | caught | package, removal |
| server | an import keeps the old prop instance id | caught | package, removal |
| server | an import accepts a head that is not the newest revision | caught | package |
| server | an import forgets where each revision came from | caught | package, removal |
| server | usage misses the assets a performance was made against | caught | package |
| server | deleting a project leaves its revisions | caught | package |
| server | a scene save skips the lock check | caught | locks, removal |
| web | one hand holding two places is not said before Save | caught | unit 6 |
| web | a reordered draft reads as a change | caught | unit 2 |
| web | a beat is moved past the end of the timeline | caught | unit 3, unit 5 |
| web | a re-pinned prop is not noticed | caught | unit 5 |
| web | an unsaved lock holds already | caught | unit 7 |
| web | choosing the prop again keeps the old revision | caught | unit 5 |
| web | a legacy binding is spanned as scene motion | caught | unit 1 |
| web | close pins share a row | caught | unit 4 |
| browser | reopening lays the refused draft over the newer revision | caught | P02 journey (desktop): Expected substring: "Revision 6 is the newest, so they were set aside" not shown |
| browser | timing-locked beat frames stay editable | caught | P02 journey (desktop): Expected: disabled / Received: enabled |
| browser | the arrow keys on a pin do nothing | caught | P02 journey (desktop): Expected: "50" / Received: "48" |
| browser | Save sends the span the draft started with | caught | P02 journey (desktop): Expected: "Revision 1 · saved" / Received: "New performance · not saved yet" |
| browser | a refused save is reported as saved | caught | P02 journey (desktop): Expected substring: "This performance is now revision 4" not shown |
| browser | selecting another object loses the unsaved draft | caught | P02 journey (desktop): Expected: "61" / Received: "60" |
| browser | leaving the scene does not ask about an unsaved performance | caught | P02 journey (desktop): Expected substring: "Discard the unsaved performance?" not shown |
| browser | a draft set aside by a newer revision is dropped without a word | caught | P02 journey (desktop): Expected substring: "Revision 5 is the newest, so they were set aside" not shown |
| browser | the panel reads the unsaved working scene | caught | P02 journey (desktop): Expected substring: "0.00–2.00 s" / Received: "0.50–2.00 s · frames 0–120" |
| browser | a hidden label stretches the page past the inspector | caught | P02 journey (desktop): the page is taller than the screen, by 827 px against at most 1 |
| browser | undo is offered against an older revision | caught | P02 journey (desktop): Expected: "Revision 3 · saved" / Received: "Revision 2 · saved" |


**Not done, and limits.**
- One span per performance, equal to the clip binding. Action spans, transitions and a clip library are P04. Nothing plays from the performance yet: the beats and contact do not move the character.
- No motion, video or game approval records. Locks and change lines are recorded so P04/V02 can key approvals on revisions.
- The performance is not part of a shot's binding or snapshot hash. A shot rendered from the scene does not yet name the performance revision; P04/V02 must add it before a take can depend on a performance.
- The revision pins the actor's and props' model assets and the clip asset by ID (each content-addressed), but does not store a rig fingerprint or clip hash of its own. The payload hash includes project-local IDs: it is recomputed on import, with the original kept as provenance. A durable, ID-free content hash for comparing across projects is not built.
- The contact target is typed in the prop's own space. There is no pick-in-viewport, no gizmo, no reachability check and no pole; P03 solves and measures contact.
- The cast references are checked against the project's authorities when saved. A deleted authority is not reported as a finding until the next save.
- An older build that imports a P02 package silently ignores the two new tables.
- History shows the newest 200 revisions.
- Leaving the Scene workspace for another workspace, or closing the page, does not ask first. That was already true of unsaved scene changes (`App.tsx` unmounts the workspace), and an unsaved performance draft is lost the same way. Opening or starting another scene does ask.
- Two tablet journeys outside P02, the music player and the person stand-in cast, fail now and then in WebKit with "access control checks" console errors from requests cancelled during a navigation. Both fail on the V01 base too.
- No WebMCP or Director Mode tool yet; P05 calls the same service.
- `scripts/verify.ps1` was not run: it restores and installs dependencies, which this offline session does not allow.
- No physical stylus or human review. The screenshots were AI-read. No provider, GPU or ComfyUI work.

**Checkpoint.** These are local commits on `feat/directed-performance-p02` in the P02 clone. Nothing was pushed.
- `affc257`: `feat: save an actor's performance in the scene as immutable revisions` (server and backend tests).
- `6f1606c`: `feat: edit an actor's performance by hand in the scene's Motion inspector` (web, unit and browser tests).

The goal ledger and the handoff are not edited on this branch; these entries are written to be merged by the coordinator. Next: P03 (contact solve and measurement) or P04 (action spans), each reading the performance through `ScenePerformanceService`.

### G01 results · consumer baseline

**What was asked.** Pick one cleared baseline. Follow it from authoring, through
an export, to Unreal after a reload. Compare the root, landmark joints and timed
events at 30, 60 and 120 Hz. Save the first divergence with units. Capture turn
and cancel failures.

**What was built.** RAC already had a way to export a packet and check the GLB and
FBX by reopening them. It had no way to put the same clip in front of several
consumers and compare what each one shows. G01 adds that, in RAC:

- `scripts/blender/library_motion_trace.py` makes a library GLB the native
  authority (a saved `.blend` and a packet) and traces any `.blend`, GLB or FBX.
- `scripts/ue5/trace_reloaded_clips.py` imports the FBX into an Unreal sandbox in
  one process and traces it in a second, fresh process. It refuses any project
  that lacks the sandbox marker.
- `src/reference_asset_compiler/motion_trace.py` compares traces and replays
  events and root travel through a small, labelled simulation.
- `rac animation trace-compare` writes the comparison as retained evidence.
- `scripts/anim/consumer_baseline.py` runs the whole chain, keeps every log, and
  never retries.

**The baseline.** Quaternius Universal Animation Library 1, Standard, under CC0
1.0. It ships a Godot GLB with 46 clips on a 53-bone rig. Four clips were used:

- Interact (61 frames): a left-hand reach that holds, then withdraws.
- Roll_RM (45 frames): a dodge roll with 499.14 cm of root travel.
- Walk_Loop (41 frames) and Idle_Loop (76 frames).

All four run at 30 fps. Declared events, kept in a sidecar beside the packet:

- Interact: grip 0.625 s, knock 0.875 s, release 1.375 s. These are HALL-010's
  frames 42, 48 and 60, with the clip starting at shot frame 27 at 24 fps.
- Roll_RM: takeoff 0.2 s, land 0.9 s.

**What was measured.** Each consumer was traced at every source frame and at 30, 60
and 120 Hz. A trace records:

- the root and six landmarks (hips, head, both hands, both feet) in UE-local
  centimetres;
- the root's heading change;
- the rest pose;
- the events the file itself carries.

Every trace was then compared with the native one.

| Consumer | Worst pose difference | First sample beyond 1 mm | Heading difference | Events |
| --- | --- | --- | --- | --- |
| Reopened GLB (Blender) | 0.004 mm (Roll_RM, right hand, 1.2 s) | none | 0° | none carried |
| Reopened FBX (Blender) | 0.007 mm (Roll_RM, right foot, 0.5 s) | none | 0° | none carried |
| Unreal 5.8.4, fresh reload | 0.263 mm (Interact, left foot, 0 s) | none | 0° | all 5, as sync markers |

The Idle_Loop difference in Unreal grows with the sampling rate: 0.044 mm at
source, 0.117 mm at 60 Hz, 0.176 mm at 120 Hz. This is interpolation between
frames, still well inside the 1 mm alarm.

Frame counts and lengths match after the reload. Unreal counts intervals (60 for
Interact's 61 samples) and reports 29.9999993 fps.

**What the pose numbers hide.** All of the following were found after the reload.

1. **Root motion is lost in Unreal.** Root motion is enabled on Roll_RM, but
   Unreal extracts nothing from it.
   - All 499.14 cm of travel stays in the pose.
   - The import adds the armature object as a new top bone, "Rig" (54 bones
     against 53), and "Rig" never moves.
   - The likely cause is that Unreal extracts root motion from that top bone.
     This was not verified by changing the export.
   - RAC's own export receipt already warned that Unreal root extraction
     "still needs destination verification". This is that verification, and it
     fails.
   - Simulation: an actor turning 90° or 180° at 0.4 s leaves the mesh up to
     499.14 cm from the capsule. The capsule should have travelled 355.29 cm
     after a 90° turn and 57.59 cm after a 180° turn.
2. **The reference pose is a clip frame, not the rest pose.** Interchange warned
   that the FBX bind poses were invalid and rebound skinning to the time-zero
   pose.
   - Unreal's reference pose equals Idle_Loop's first frame: 0.00 mm at every
     landmark.
   - It is 699 mm from the authored rest at the right hand.
   - What this does to skin deformation was not measured, because no rendering
     was allowed.
3. **Bones are renamed.** Dots become underscores (`DEF-hand.L` → `DEF-hand_L`).
4. **Events survive only as sync markers.** The GLB and FBX files carry no events.
   Events reached Unreal only because the sandbox importer wrote them as sync
   markers.
   - Interact's markers came back exact.
   - Roll_RM's came back as 0.200000003 s and 0.899999976 s (float32).
   - Simulation: the takeoff marker fires one tick late at 30, 60 and 120 Hz
     (33.3, 16.7 and 8.3 ms late). 0.2 s falls exactly on a tick, and the stored
     time is just past it.
5. **Smaller findings.** The library carries a stray skinned "Icosphere" mesh, and
   Interchange reports no smoothing groups.

**Cancel results (simulation).** These replay Interact's reloaded events at 30, 60
and 120 Hz, with the grip–release contact.

| Cancelled at | Events that fire | Contact |
| --- | --- | --- |
| 0.5 s, before the grip | none | never opens |
| 1.0 s, during the contact | grip and knock | released once, by the cancellation |
| 1.6 s, after the release | grip, knock and release | released once, by the release |

The reloaded ticks match the authored ticks in every Interact case.

**Decisions made without the artist.**

- I chose UAL1 because it is CC0, already on this machine, and has a reach, a
  root-motion move and two loops.
- The library has no cleared turn clip. Turns are therefore an actor-yaw turn
  during Roll_RM, in simulation.
- I placed Interact's events to match HALL-010's beats at 24 fps. The library
  reaches with the left hand; HALL-010 names the right palm.
- I set the playback alarm at 1 mm, the goal's figure, for every rate.
- I did not fix root extraction or the bind pose. G01 records the baseline; the
  fixes belong to later milestones, and RAC first.

#### Run record

| Item | Value |
| --- | --- |
| RAC | clone of `main` @ `1db6b77`; branch `feat/directed-performance-g01` @ `ade44f8` |
| Python | 3.12.7; numpy 2.1.3, scipy 1.15.1, pytest 9.0.3, ruff 0.16.5 |
| Blender | 5.3.0, background, factory settings, CPU only |
| Unreal | 5.8.4-58902052 `UnrealEditor-Cmd.exe` with `-run=pythonscript -unattended -nullrhi -nosplash -nopause -nosound`; content-only sandbox project; Interchange FBX import |
| Library | UAL1 Standard Godot GLB, sha256 `1b7bf6786636…`; license text sha256 `11eac7504a28…` (CC0 1.0) |
| Events sidecar | `declared-events.json`, sha256 `3ee13f330726…` |
| Run | attempt `a4`. Times in seconds: native 3.2, inspect 1.9, export 4.4, GLB trace 1.6, FBX trace 1.8, Unreal import 8.8, Unreal reload trace 7.7. Every step exited 0. |
| Retained | `scratchpad\g01-evidence\a4\` holds `baseline.json` (`error: null`), `comparison.json` (sha256 `c127cc2a15ce…`), `simulations.json` (`a3296b64eb7d…`), every trace, log and export. The sandbox is `scratchpad\ue-sandbox\RACTraceSandbox\`. |
| GPU | none used: Unreal ran with `-nullrhi`, Blender only reopened and exported files |

The command, from the RAC clone (local paths shortened):

```powershell
py -3.12 scripts/anim/consumer_baseline.py sandbox --output <scratch>\ue-sandbox\RACTraceSandbox
py -3.12 scripts/anim/consumer_baseline.py run --library <UAL1>\Godot\AnimationLibrary_Godot_Standard.glb --license <UAL1>\License.txt --clips Interact,Roll_RM,Walk_Loop,Idle_Loop --fps 30 --events <scratch>\g01-evidence\declared-events.json --blender <Blender 5.3>\blender.exe --unreal-cmd <UE_5.8>\Engine\Binaries\Win64\UnrealEditor-Cmd.exe --sandbox <scratch>\ue-sandbox\RACTraceSandbox\RACTraceSandbox.uproject --output <scratch>\g01-evidence\a4 --contact grip,release --cancel 0.5,1.0,1.6 --turn Roll_RM:90:0.4 --turn Roll_RM:180:0.4
```

Attempts `a1`–`a3` were earlier manual runs. They were made while the trace
scripts were still changing (event placement, mesh choice, an API that does not
exist in 5.8). `a3` is kept; its numbers agree with `a4`. Only `a4` comes from
the committed code.

The P03 branch changed the Blender trace script (it can now follow a point in a
bone). The whole chain was therefore run again as `p03-evidence\a5`. Every
consumer had the same findings and the same worst differences (0.0043, 0.0065
and 0.2632 mm).

#### Tests and checks

| Check | Result |
| --- | --- |
| `py -3.12 -m pytest tests/test_motion_trace.py` | 17 passed |
| `py -3.12 -m pytest` (whole RAC suite, G01 commit alone, via `scripts/verify.py`) | 1537 passed, 62 skipped, 217 subtests passed, 171.6 s |
| `py -3.12 -m ruff check src tests scripts` | all checks passed |
| `py -3.12 scripts/check_stage_syntax.py` | 460 stage files parsed, 0 failed |
| `scripts/verify.py` with `PIP_NO_INDEX=1` | pytest, ruff and stage syntax passed. The wheel build stopped: its isolated build needs `hatchling>=1.26` from PyPI. hatchling is not installed here, and nothing was downloaded. So the wheel build and the installed-wheel check did not run (log: `verify-g01.log`). |

#### Detection and sabotage

Each guard was broken on its own, the G01 tests were run, and the file was
restored and its hash checked. `scratchpad\g01-evidence\sabotage-results.json`
holds the output.

| Row | Guard broken | Result |
| --- | --- | --- |
| G1 | 1 mm pose alarm (raised to 10 mm) | caught |
| G2 | the first divergence is the earliest sample | **missed, then caught** |
| G3 | different sampling is not compared point by point | caught |
| G4 | a vanished event is reported missing | caught |
| G5 | an event moved by more than half a frame | caught |
| G6 | float requantization is recorded | caught |
| G7 | renamed bones are a finding | caught |
| G8 | an extra skeleton root is a finding | caught |
| G9 | a changed rest/bind pose is a finding | caught |
| G10 | root travel left in the pose is not extraction | caught |
| G11 | non-finite positions are refused | caught |
| G12 | `within_threshold` counts pose divergence | caught |
| G13 | events fire on their first crossing | caught |
| G14 | cancellation releases an open contact | caught |
| G15 | nothing fires after a cancellation | caught |
| G16 | authored and reloaded ticks are compared | caught |
| G17 | the actor's turn bends capsule travel | caught |
| G18 | travel left in the pose separates mesh and capsule | caught |
| G19 | comparison evidence is retained, not overwritten | caught |
| G20 | the driver runs Unreal only in a marked sandbox | caught |
| G21 | the Unreal script refuses an unmarked project | caught |

G2 was a real test gap. The test put only one sample over the alarm, so
"report the last one" looked the same as "report the first one". The test now
has a larger divergence after the first one and checks both the first divergence
and the worst. It was rerun and caught. The record is in
`sabotage-results-G2-rerun.json`.

The Blender trace script's own refusals (one armature, unit scale, the
declared-events schema) are not unit-tested: they need Blender. The a4 run
exercised the passing path only.

#### Limits

- **Simulated, not played.** Turn and cancel are a fixed-tick simulation of the
  reloaded data. They are not Unreal's notify dispatch, montage blending or
  character movement. No PIE, no game code and no cooked build ran, because
  rendering and GPU work are not allowed on this driver.
- **Skeleton only.** The comparison covers the skeleton and declared events. Skin
  deformation, the effect of the time-zero rebind, and intersections are not
  measured.
- **Root cause not proven.** The cause of the lost root motion ("Rig" as the top
  bone) is likely but untested. A fix belongs in RAC's export, proven there first.
- **Not human-reviewed.** No human looked at any motion. Nothing here is an
  artistic judgement.

#### Checkpoint

The RAC branch `feat/directed-performance-g01` @ `ade44f8` is local only. It was
landed in the real RAC checkout as a ref, not pushed.

Next:

- P03 builds on this branch.
- The root-extraction and bind-pose findings should become RAC export fixes,
  each proven with this trace before any consumer relies on root motion or the
  rest pose.

### P03 results · one interaction candidate

**What was asked.** RAC goes first. Produce one bounded interaction candidate and
a versioned receipt. Include an explicit target calibration, contact intervals,
and event times in both source and output. Deliver corrected and baseline clips,
reopened GLB and FBX, measured contact, and evidence that mesh and bind are
unchanged. An unreachable anchor must fail clearly.

**What was built, in RAC.** A new `run-stage` stage, `interaction-candidate`. It
is a narrow, versioned operation that Framewright's P04 can call through the same
CompilerGateway path it already uses for other stages.

- `src/reference_asset_compiler/animation_interaction.py` checks the request,
  calibrates the anchor, holds the contact with RAC's existing `solve_contact`
  and measures it.
- `scripts/anim/interaction_candidate.py` runs the export and reopen checks and
  writes the receipt.
- `stages.py` registers the stage, including the request version it `accepts`.
- `scripts/blender/library_motion_trace.py` can now follow a point fixed in a
  bone, which is how the palm is measured in the reopened files.
- `docs/ANIMATION_INTERACTION.md` describes the schema, and section 15 of
  `docs/BROWSER_STUDIO_CONTRACT.md` points to it.

**How it works.** These steps run in order:

1. Read the request, then load the inspected recipe. Every hash is checked.
2. Find the source frames on either side of the contact (0.6 s and 1.4 s for
   grip 0.625 s and release 1.375 s). Hold the palm fully on those frames and
   everything between them, and ease 0.1 s outside them. This makes every moment
   of the contact interpolate between two frames that are both on the anchor.
3. Solve the contact with the unchanged two-bone solver.
4. Measure the palm against the anchor in the baseline and in the candidate.
5. Export both clips through RAC's existing export, which reopens GLB and FBX
   and checks every bone at every frame.
6. Reopen the candidate GLB and FBX in Blender, follow the palm in each, and
   measure it again.
7. Compare the two exported models.

Nothing is retimed and no metadata is removed. The receipt says `retimed: false`.

**The HALL-010 case.**

- **Clip.** UAL1 `Interact` (61 frames at 30 fps, 2 s): a reach that holds, then
  withdraws. It is CC0, the same library as G01.
- **Effector.** `DEF-upper_arm.L` → `DEF-forearm.L` → `DEF-hand.L`.
- **Palm point.** Half-way from the wrist to the middle knuckle,
  (−0.02, −6.08, 0.26) cm in the hand's axes.
- **Anchor.** `door.handle` at (14.2, 54.3, 127.59) cm in actor space, facing
  the actor (normal 0, −1, 0). Calibration is `explicit`.
- **Shot placement.** The clip starts at shot frame 27 at 24 fps.

| Event | Source time | Shot frame | Notes |
| --- | --- | --- | --- |
| grip | 0.625 s | 42 (1.75 s) | opens the contact |
| knock | 0.875 s | 48 (2.0 s) | |
| release | 1.375 s | 60 (2.5 s) | closes the contact |
| rearFootPlant | 2.2917 s | 82 | after the 2 s clip; reported as not covered, not attached |

**Contact, grip to release.** The packet is measured at twice the source rate.
The reopened files are measured at source, 60 and 120 Hz.

| | Drift along the surface | Penetration | Verdict (10 mm, 5 mm) |
| --- | --- | --- | --- |
| Baseline (packet) | 311.48 mm, worst at release | 19.47 mm | fails |
| Candidate (packet) | 0.039 mm | 0.042 mm | passes |
| Candidate, reopened GLB | 0.041 mm | 0.055 mm | passes |
| Candidate, reopened FBX | 0.042 mm | 0.055 mm | passes |

The small remaining error falls between source frames, just after the grip, at
60 and 120 Hz. At source frames it is under 0.001 mm.

**Mesh and bind.**

- **Only the arm changed.** Only the three chain bones' tracks differ; the
  receipt lists any other bone that changed, and none did.
- **Exported model unchanged.** The baseline and candidate GLBs have the same
  model fingerprint (`de8e3e37…`): geometry, UVs, indices, weights, skin bind,
  materials and images. The candidate also matches the full library export from
  the same native character (`compare-models`, preserved).
- **Native character unchanged.** Its fingerprint was the same before and after
  both exports.
- **Round trips.** Worst errors were 0.0002 cm and 0.0012° for GLB and FBX.

**The unreachable anchor.** The same request, with the anchor 150 cm further
along +Y, is refused in 1.6 s. No output, receipt or attempt folder is written.
The message is:

> anchor door.handle is out of reach of left_palm: unreachable contact at
> 0.5333s; adjust pelvis/target first. The shoulder end of the chain is
> 205.7-207.7 cm from the anchor during the contact; the limb reaches 54.7 cm.
> Move the anchor, the actor or the pose first.

**The interface, for P04.** A full copy is in `scratchpad\p03-evidence\interface\`:

- `README.md` and `SCHEMA.md`;
- the example request, run-stage result, receipt and refusal;
- the candidate GLB and FBX, and the baseline GLB.

In short:

- **Operation.** `interaction-candidate`, `contract_version` 1. It accepts
  `reference-asset-compiler.interaction-request.v1` and produces
  `reference-asset-compiler.interaction-receipt.v1`.
- **Request.** `schema`, `request_id`, `recipe` {path, sha256}, `clip`,
  `effector` {name, chain[3], offset_cm, pole?}, `anchor` {id, surface_normal,
  calibration: explicit position_cm | effector_at source_s + adjust_cm},
  `contact` {opens, closes, blend_s}, `events` [{name, source_s}], `placement`
  {rate {numerator, denominator}, clip_start_frame}, `tolerances` {drift_mm,
  penetration_mm}. Unknown fields are refused.
- **Receipt.** Hashes of every input and output; `skeleton_bones`, `units`,
  `motion` (fps, frames, in place, not retimed); `anchor` and its calibration;
  `contact` (interval, held frames, solved interval); `events` (source s, output
  s and frame, on_frame); `events_not_covered`; baseline, candidate and reopened
  contact; `untouched_bones`; `exports`; `model_comparison`; `attempt_directory`;
  `contact_passed`. `human_approved`, `production_ready` and `gameplay_tested`
  are always false.
- **Invocation.**
  `rac run-stage interaction-candidate --source request.json --output <attempt>\candidate.glb --report <attempt>\receipt.json --blender <blender>`.
  It is discovered with `rac run-stage --list`. An unknown stage or request
  version means the capability is unavailable.

**Decisions made without the artist.**

- **Left palm, not right.** HALL-010 names `actor.rightPalm`. The only cleared
  reach clip reaches with the left hand, so the candidate holds the left palm.
  It is named `left_palm` and nothing pretends it is the right one.
- **Anchor placement.** The handle is 4 cm below where the library palm arrives
  at grip. This gives the solver a real correction to make while staying
  reachable. It is my calibration, not a measured set.
- **Palm point.** I chose the half-way point from wrist to middle knuckle; the
  library has no palm bone.
- **Ease time.** 0.1 s on either side of the held frames. A shorter ease is
  allowed if the clip has no room.
- **Version 1 is narrow.** One contact, a stationary actor, no root motion.
  Several contacts and moving actors are refused rather than approximated.

#### Run record

| Item | Value |
| --- | --- |
| RAC | branch `feat/directed-performance-p03` @ `2e1d366`, on G01 `ade44f8`, on `main` `1db6b77` |
| Python | 3.12.7; numpy 2.1.3, scipy 1.15.1, pytest 9.0.3, ruff 0.16.5 |
| Blender | 5.3.0, background, factory settings, CPU only |
| Recipe | `p03-evidence\a5\inspect\recipe.json`, made by `consumer_baseline.py run` with the P03 trace script. The a5 run also repeats G01: same findings, same worst differences (0.0043, 0.0065 and 0.2632 mm). |
| Candidate run | `p03-evidence\runs\r4\`: `ok: true`, 12.4 s, candidate GLB sha256 `b0ba2449fb94…`. This is the same GLB as runs r1 and r3 from earlier code, so the GLB is deterministic. The FBX hash differs on every export. |
| Refusal run | `p03-evidence\runs\u2\`: `ok: false`, exit 1, only the run-stage stdout and stderr captures. |
| Earlier attempts | r1 (before the reopened-file measurement), r2 (refused: the recipe still bound the older trace script — RAC's own hash check working), r3 (before the `contact_passed` helper), u1 (same refusal). All are kept. |
| GPU | none |

#### Tests and checks

| Check | Result |
| --- | --- |
| `py -3.12 -m pytest tests/test_animation_interaction.py tests/test_motion_trace.py` | 39 passed (22 new tests for P03, counting each parameter case; 17 for G01) |
| `py -3.12 -m pytest` (whole suite at `2e1d366`, via `scripts/verify.py`) | 1559 passed, 62 skipped, 217 subtests passed, 252.7 s (G01 alone: 1537; the difference is the 22 new cases) |
| `py -3.12 -m ruff check src tests scripts` | all checks passed |
| `py -3.12 scripts/check_stage_syntax.py` | 461 stage files parsed, 0 failed |
| `scripts/verify.py` with `PIP_NO_INDEX=1` | pytest, ruff and stage syntax passed. The wheel build stopped, as it did for G01: its isolated build needs `hatchling>=1.26` from PyPI, which was not downloaded. So the wheel build and the installed-wheel check did not run (log: `verify-p03.log`). |

#### Detection and sabotage

Each guard was broken on its own, the P03 tests were run, and the file was
restored and its hash checked. Each row was caught by the test written for it.
The output is in `p03-evidence\sabotage-results.json`.

| Row | Guard broken | Result |
| --- | --- | --- |
| P1 | an unsupported request version is refused | caught |
| P2 | unknown request fields are refused | caught |
| P3 | the chain is exactly three bones | caught |
| P4 | a moving actor is refused | caught |
| P5 | a zero surface normal is refused | caught |
| P6 | contact events must be declared | caught |
| P7 | a root-motion clip is refused | caught |
| P8 | contact events outside the clip are refused | caught |
| P9 | events after the clip are reported not covered | caught |
| P10 | shot frames are mapped exactly (no rounding) | caught |
| P11 | the contact opens before it closes | caught |
| P12 | the calibration time lies in the clip | caught |
| P13 | the bracketing source frames are held fully | caught |
| P14 | an unreachable anchor is refused with distances | caught |
| P15 | the baseline is measured against the anchor | caught |
| P16 | penetration is depth through the surface | caught |
| P17 | tolerances decide `passed` | caught |
| P18 | only the chain may change | caught |
| P19 | reopened files are measured inside the contact only | caught |
| P20 | a reopened file that drifts fails | caught |
| P21 | the verdict needs every reopened file | caught |
| P22 | earlier outputs and receipts are never replaced | caught |
| P23 | the listing names the accepted request version | caught |

**What made the reopened-file rows testable.** P19–P21 use a stand-in Blender, a
small script that writes a trace with a known drift, so the measurement plumbing
is tested without Blender. Only the real r4 run proves that Blender follows the
palm.

**One defect found during building.** The first design eased inside the contact
interval. That left the palm 1.9 mm off the anchor at the grip instant in the
test fixture, because the grip falls between source frames. The hold now covers
the bracketing frames, and P13 guards it.

#### Limits

- **Not looked at.** No person has seen the candidate. A held hand can still read
  as stiff or wrong, and that is the artist's call.
- **Skeletal contact only.** The contact point is skeletal. The skinned palm
  surface, the fingers' grip and door collision are not measured.
- **GLB only for mesh and bind.** The mesh and bind comparison is over the GLB
  payload. The FBX's mesh is not compared separately. The FBX's bones are
  checked by the export round trip and the palm measurement.
- **Not in Unreal.** The candidate was not imported into Unreal. G01 shows what
  would happen: no events in the file, and the time-zero bind pose. These
  matter before P04 relies on Unreal.
- **Library stands in for the set.** HALL-010's actual set, actor placement and
  right-hand performance are not available offline. A library clip stands in.

#### Checkpoint

The RAC branch `feat/directed-performance-p03` @ `2e1d366` is local only. It was
landed in the real RAC checkout as a ref, not pushed.

Next, P04 (Framewright):

- write the request from its own IDs;
- call the stage through CompilerGateway;
- refuse when the stage or request version is missing;
- show the receipt for review.

That is Framewright work, and it was not started here.

### P04 results, RAC side · an inspected recipe from a licensed library

**What was asked.** Framewright's P04 must call the compiler with IDs and
validated parameters only. P03's `interaction-candidate` needs an inspected
`animation-recipe.v1`, which binds a native `.blend`, a packet, a skeleton and
license records by hash. Framewright holds none of those. Add one narrow,
version-negotiated stage that builds that recipe from a licensed library GLB, so
Framewright can chain `animation-recipe` → `interaction-candidate` through
`rac run-stage`.

**What was built, in RAC.** A new `run-stage` stage, `animation-recipe`.

- `src/reference_asset_compiler/animation_recipe.py` checks the request, reads the
  GLB's JSON chunk without Blender, and builds the native command and the recipe.
  It also describes the inspected skeleton and clips for the receipt.
- `scripts/anim/animation_recipe.py` runs the stage. It binds the library in
  Blender, writes and inspects the recipe, and writes the receipt.
- `scripts/anim/consumer_baseline.py` now builds its native step and its recipe
  with the same two shared functions, instead of its own copy. The shared builder
  reproduces P03's `a5/recipe.json` exactly.
- `stages.py` registers the stage, including the request version it `accepts`.
- `schemas/animation-recipe-request.schema.json` publishes the request's shape. A
  test keeps it in step with the code.
- `docs/ANIMATION_RECIPE.md` describes the contract. Section 16 of
  `docs/BROWSER_STUDIO_CONTRACT.md` points to it, and the `recipe` row of
  `docs/ANIMATION_INTERACTION.md` names the new stage.

**How it works.** These steps run in order:

1. Validate the request before reading anything. Unknown fields are refused.
2. Verify the library and license-text hashes.
3. Read the GLB's JSON chunk. Every requested clip must be one of its animations,
   and its skins must form exactly one armature. Both are checked before Blender
   starts.
4. Bind the native authority with `library_motion_trace.py native`, as G01 did.
   This writes `native.blend`, `clips.json` and the native trace, with declared
   events beside each clip.
5. Write `animation-recipe.v1` and inspect it with `animation_pipeline.py inspect`.
6. Copy the inspected recipe to `--output` and reload it through `load_recipe`,
   which checks every hash again. Then write the receipt.

The rest stays in `<output-stem>-recipe-attempt###` beside the output. A failure
keeps that folder and adds `failure.json`.

**The contract.**

```
rac run-stage animation-recipe --source <request.json> --output <recipe.json> --report <receipt.json> --blender <blender>
```

- **Request** (`reference-asset-compiler.animation-recipe-request.v1`):
  - `request_id`;
  - `library` `{path, sha256}` (a `.glb`);
  - `license` `{id, evidence {path, sha256}}`, where `id` is one of `CC0-1.0`,
    `CC-BY-4.0` or `CC-BY-SA-4.0`;
  - `clips`;
  - `rate` `{numerator, denominator}`, a whole number of frames per second;
  - optional `events` `{clip: [{name, source_s}]}`;
  - `asset`, a label.
- **Receipt** (`reference-asset-compiler.animation-recipe-receipt.v1`,
  `contract_version` 1):
  - `request_id`;
  - every input and output hash;
  - `recipe` `{path relative to the receipt, sha256}`;
  - `skeleton`: bone count, ordered names, parents, units and coordinates;
  - per clip: `duration_s`, `frame_count`, `rate`, `root_motion` and `in_place`,
    `loop` and `events`;
  - `human_approved: false` and `production_ready: false`.
- **Refusals** print `[RECIPE] FAILED: <reason>` and exit 1. `run-stage` passes the
  reason on as `error`. These are refused by name before Blender starts, and
  nothing is written:
  - a clip not in the GLB, with the clips it does hold;
  - more than one armature, or none;
  - missing license evidence, or a license the policy does not admit;
  - a hash mismatch, for the library or the license evidence;
  - a missing file;
  - unknown or missing fields, or an unsupported version;
  - an existing output or report.

  A refusal inside Blender names the step and the reason Blender gave.

**Chain proof.** Run on commit `3eed73c` with Python 3.12.7 and Blender 5.3.0, in
background with factory settings, CPU only and offline. The library was the same
CC0 Quaternius UAL1 Standard GLB as G01 (sha256 `1b7bf6786636…`), with its
License.txt (`11eac7504a28…`).

1. `animation-recipe` for `Interact` at 30/1, with grip 0.625 s, knock 0.875 s and
   release 1.375 s. It finished in 5.6 s: native binding 2.8 s and inspection
   2.5 s.
   - Receipt: 53 bones, root first; units cm, Z up, xyzw, UE-local.
   - Interact: 61 frames, 2.0 s, 30/1, `root_motion` false, and the three events.
   - The Interact tracks are bit-identical to P03's `a5` packet. The skeleton is
     identical except for its `source_sha256`.
2. `interaction-candidate` with P03's `example-request.json`, changed only to point
   at the new recipe (path and sha256). It finished in 11.3 s.

| Measure (limits 10 mm drift, 5 mm penetration) | P03 (`a5` recipe) | P04 chain (`animation-recipe` recipe) |
| --- | --- | --- |
| Baseline drift / penetration | 311.4761 / 19.4690 mm (fails) | 311.4761 / 19.4690 mm (fails) |
| Candidate, packet | 0.03903 / 0.04175 mm | 0.03903 / 0.04175 mm |
| Reopened GLB | 0.04128 / 0.05527 mm | 0.04128 / 0.05527 mm |
| Reopened FBX | 0.04168 / 0.05542 mm | 0.04168 / 0.05542 mm |
| Events (shot frames) | grip 42, knock 48, release 60; rearFootPlant 82 not covered | the same |
| Bones changed | only the three chain bones | the same |
| Model fingerprint | `de8e3e37…`, preserved | `de8e3e37…`, preserved |

The chain was also run on Python 3.11.9 (`r1`/`c1`) and on the pre-commit tree
(`r2`/`c2`). Every contact number was identical to the last digit.

Each run makes a new native `.blend`, with a new hash. The packet and recipe
hashes change with it, but the motion does not.

Real refusal (`x3`): a request for `Door_Knock` was refused with "clip Door_Knock
is not in AnimationLibrary_Godot_Standard.glb; it holds: A_TPose, …", and nothing
was written.

**Tests and checks** (Python 3.12.7, the G01/P03 interpreter, offline):

| Check | Result |
| --- | --- |
| P03 baseline (`2e1d366`, P03 helper) | 1559 passed, 62 skipped |
| Whole suite at `3eed73c` | 1593 passed, 62 skipped, 217 subtests passed: 34 new, same skips |
| Whole suite at `a9d4717` | 1594 passed, 62 skipped, 217 subtests passed (35 new in all; same skips) |
| `tests/test_animation_recipe.py` | 34 passed |
| `py -3.12 -m ruff check src tests scripts` (ruff 0.16.5) | all checks passed |
| `py -3.12 scripts/check_stage_syntax.py` | 462 stage files parsed, 0 failed |
| Wheel build | not run: `hatchling` is not installed for either interpreter, and nothing was downloaded |

On Python 3.11.9, the `python` on PATH, the counts differ but the change is the
same:

- P03's tree, exported with `git archive`: 1554 passed, 67 skipped.
- P04: 1587 passed, 67 skipped, with an identical skip list.

**Sabotage.** One deliberate break at a time, each run against
`tests/test_animation_recipe.py` (or `tests/test_motion_trace.py` for S19–S20).
After each break the file was restored from the bytes read before it and touched.
The tree was then confirmed identical by hash, and the suite was rerun green
(34 passed; 18 passed for S19–S20). The harness ran in the foreground. Results
are in `sabotage-results.json`.

| Row | Break | Caught by | Reason read |
| --- | --- | --- | --- |
| S01 | unknown request fields accepted | `test_malformed_requests_are_refused_before_anything_is_read` | DID NOT RAISE RecipeRefused (native_blend) |
| S02 | missing license not refused by name | `test_license_evidence_that_changed_or_is_missing_is_refused` | "license must give id and evidence" ≠ "needs license evidence" |
| S03 | library hash not verified | `test_a_library_whose_bytes_changed_is_refused_and_nothing_is_written` | error was a launch failure, not "library: hash mismatch" |
| S04 | clip absent from the GLB not checked | `test_a_clip_the_library_lacks_is_refused_before_blender_starts` | DID NOT RAISE; stage error ≠ "clip Wave is not in Library.glb" |
| S05 | zero armatures accepted | `test_the_library_is_checked_for_its_clips_and_one_armature_without_blender` | DID NOT RAISE for 0 armatures |
| S06 | skins counted, not skeletons | same | `assert 2 == 1` (two skins over one skeleton) |
| S07 | receipt claims human approval | `test_the_stage_binds_inspects_and_describes_the_recipe` | `assert True is False` |
| S08 | recipe path absolute, not relative | same | absolute path ≠ `recipe.json` |
| S09 | duration counts frames, not intervals | `test_the_inspected_facts_come_from_the_packet_and_skeleton` | clip facts differ |
| S10 | root-motion flag dropped | `test_the_stage_binds_inspects_and_describes_the_recipe` | `assert False is True` (Roll_RM) |
| S11 | events written under a key the binder ignores | `test_declared_events_are_written_in_the_binders_own_form` | `source_s` ≠ `time_s` |
| S12 | existing report overwritten | `test_an_existing_output_or_report_is_never_replaced` | no "choose a fresh output and report" |
| S13 | non-whole rates accepted | `test_malformed_requests_are_refused_before_anything_is_read` | DID NOT RAISE (30000/1001) |
| S14 | Blender's refusal reason lost | `test_a_refusal_inside_blender_is_named_and_leaves_no_recipe` | "failed: exit 1" ≠ "failed: one armature required…" |
| S15 | stage advertises another version | `test_the_stage_is_listed_with_the_request_version_it_accepts` | accepts v2 ≠ v1 |
| S16 | baseline driver keeps its own recipe copy | `test_the_baseline_driver_builds_its_recipe_with_the_shared_builder` | functions differ (`is`) |
| S17 | published schema lets unknown fields through | `test_the_published_schema_describes_the_request_the_stage_accepts` | `additionalProperties` true |
| S18 | a crash that is not a refusal loses its reason | `test_a_refusal_inside_blender_is_named_and_leaves_no_recipe[RuntimeError…]` | "failed: exit 1" ≠ "failed: the library importer stopped" |
| S19 | FBX keeps the armature's own name over a native root | `test_a_native_root_bone_stays_the_fbx_top_bone_so_unreal_can_extract_its_travel` | `'Rig' == 'Armature'` |
| S20 | a synthetic root's armature renamed too | same | `'Armature' == 'Rig'` |

20 of 20 caught. Only the headless Unreal run, not a unit test, catches an exporter
that computes the right name and then does not apply it. That run is below.

#### Optional: the two Unreal import defects G01 found

Both were investigated headless with Unreal 5.8.4 `UnrealEditor-Cmd.exe -nullrhi`.
The project was the marked sandbox `scratchpad\ue-sandbox\RACTraceSandbox`, and
`consumer_baseline.py run` used G01's arguments (UAL1 Interact, Roll_RM,
Walk_Loop and Idle_Loop at 30 fps). There was no GPU and no rendering, and each
attempt imported into a fresh `/Game/Trace_<attempt>` folder.

**1. Root motion is lost: fixed, in a separate commit (`a9d4717`).**

*Cause.* Unreal makes the FBX armature node "Rig" a new, motionless top bone and
takes root motion from it. The travel lives in the native `root` bone below it.

*Fix.* In `scripts/blender/animation_packet.py`, when the native skeleton has its
own `root` bone, the armature object is exported to FBX as `Armature`, which Unreal
drops. A synthetic packet root (the armature object's own animation) keeps the old
behaviour. The export receipt now records `fbx_armature_name`.

| Unreal, after a fresh reload | Before (`u0`, `3eed73c`) | After (`u3`, fix) |
| --- | --- | --- |
| Skeleton bones / top bone | 54 / `Rig` | 53 / `root` |
| Roll_RM travel extracted | 0.0 cm | 499.143 cm (authored 499.143 cm) |
| Roll_RM travel left in the pose | 499.143 cm | 0.0 cm |
| Turn simulation at 60 Hz, 90° at 0.4 s: capsule travel / mesh–capsule separation | 0.0 / 499.14 cm | 353.99 / 0.0 cm (authored 353.99 / 0.0) |
| Same, 180° | 0.0 / 499.14 cm | 38.40 / 0.0 cm (authored 38.40 / 0.0) |
| Finding "root motion not extracted" | present | gone |
| Worst landmark difference: GLB / FBX / Unreal | 0.0043 / 0.0065 / 0.2632 mm | 0.0043 / 0.0065 / 0.2632 mm (unchanged) |

`u0` reproduces P03's `a5` findings exactly. `u1` was the first try of the same
rename and gave the same result as `u3`.

**2. The reference pose is a clip frame: not fixed.**

*What the Unreal source says.* The cause is in Unreal's own Interchange source
(installed with the engine):

- `Parsers/Fbx/Private/FbxScene.cpp:720` marks the root joint's bind pose invalid
  when `FbxPose::IsValidBindPoseVerbose` fails at a 0.0001 tolerance.
- `InterchangeGenericCommonSkeletalMeshesAndAnimationsProperties.cpp` then rebinds
  the skin to the time-zero pose. That is the first take, Idle_Loop, because the
  takes are sorted by name.

*What was tried.* Blender's exporter does put every bone in the bind pose.
Exporting the FBX from the rest pose instead of the first clip's frame 0 (`u2`)
changed nothing: the "invalid bind poses" warning stayed, and so did the 699.161 mm
gap at the right hand.

*Why it stops here.* Finding which node or matrix fails the SDK check needs the
FBX SDK or a debugger. Neither is available headless here, so this was not pursued
further. Adding a fake rest take that sorts first would hide the defect, not fix
it.

#### Run record

| Item | Value |
| --- | --- |
| RAC | scratch clone `scratchpad\rac-dp`, branch `feat/directed-performance-p04` from P03 `2e1d366`: `3eed73c` (stage), `a9d4717` (Unreal root). Landed as a ref in `the artist's RAC checkout` by `git fetch`. That checkout stayed on `main` with its 17 uncommitted files untouched. |
| Python | 3.12.7 (numpy 2.1.3, scipy 1.15.1, pytest 9.0.3, ruff 0.16.5); also 3.11.9 for a second suite run and chain |
| Blender | 5.3.0 (Steam install), `-b --factory-startup`, CPU only |
| Unreal | 5.8.4 `UnrealEditor-Cmd.exe -run=pythonscript -unattended -nullrhi -nosplash -nopause -nosound`, sandbox project only |
| Network | `HTTP_PROXY`/`HTTPS_PROXY=http://127.0.0.1:9`; no installs, downloads, credentials, GPU work, ComfyUI or paid APIs |
| Author | the artist's GitHub no-reply identity, with the Claude co-author line |

#### Evidence locations (all under `scratchpad\p04-evidence\`)

- `interface\`:
  - `animation-recipe-request.v1.schema.json`, also in the repo as
    `schemas/animation-recipe-request.schema.json`;
  - `SCHEMA.md`, a copy of `docs/ANIMATION_RECIPE.md`;
  - `example-request.json`, `example-receipt.json` and
    `example-run-stage-result.json` (`r3`);
  - `example-refused-request.json` and `example-refusal.json` (`x3`);
  - `example-interaction-request.json` and `example-interaction-receipt.json`
    (`c3`);
  - `run-stage-list-entry.json`, the exact `run-stage --list` entry at `3eed73c`.
- `chain\`: the request files, the recipe runs `r1`–`r3`, the interaction runs
  `c1`–`c3`, the refusals `x1` and `x3`, and the full `run-stage --list` output.
- `ue\u0`–`u3`, and `ue-findings.py`, which summarises them.
- `sabotage.py` and `sabotage-results.json`.
- `logs\`: every suite run, both skip lists, the sabotage log and the baseline
  export `base-p03\`.

#### Not done

- **Unreal's reference pose.** It is still the first take's frame 0; see above.
- **Wheel build.** `hatchling` is missing and nothing was downloaded.
- **Framewright's consumer.** The P04 CompilerGateway call is not part of this
  helper's scope, and nothing in Framewright was edited.
- **Real-Blender tests.** The `RAC_BLENDER`-gated real-Blender tests were not
  enabled. The real-Blender proof is the chain and the Unreal runs above.
- **Human checks.** There was no hands-on visual or artistic check, no Unreal
  rendering and no cooked build.
- **Push.** Nothing was pushed.

### P04 results, Framewright side · motion candidates from a cleared library

Recorded on 18 December 2026.

**Run record.** Branch `feat/directed-performance-p04` in its own plain clone
(`scratchpad\p04fw`), cut from `9063e56`. Commits `817b30f` (server,
migration v36, tests), `8ccef46` (Motion candidate panel, stand-in compiler
stages, e2e), `a9c3821` (opt-in real-compiler check), `3a7d2e5` (the panel
opens on demand), `71c3519` (button style) and `82d29a3` (two checks now fail
on an assertion). Merged into the integration branch `feat/directed-performance`
as `4dc9e9f`, after V01b and P05; the migrations run v35, v36, v37 in order.
After that merge: focused backend (directed performance, portable project,
migration, MCP, Meta Muse, hosted, compiler) 186 passed, 1 skipped (the
opt-in real-compiler fact), 0 failed; `npm run check` 227 passed. Finding 4
below (CA1861 breaking the Release `--warnaserror` build) was fixed on the
integration branch in `6181e6c`, together with three more of the same warning
in the P05 tests. Evidence (logs, screens, real-compiler output, sabotage
results) is in `scratchpad\p04-evidence\framewright\`; log names below are
relative to it. .NET 10.0.203, Node 22.15.0, Playwright 1.64.1, RAC `a9d4717`,
Blender 5.3 on the CPU. Offline; no GPU, credentials or provider calls.

#### What P04 adds

**Action library.** Nine actions: idle, approach, stop, look, reach, grip,
release, step back and pivot. Each has a target kind: none, a point
(approach, look) or an anchor (reach, grip, release). Each also lists the
variations it allows. Coverage comes from server-side cleared libraries in
`Integrations:ReferenceAssetCompiler:MotionLibraries`. Each covered action
declares its clip, its source in and out points, its entry and exit feet,
its speed in cm/s, a loop flag and its events. The browser never sees a path.

An action is unavailable, with the reason, in four cases:
- no cleared source covers it;
- the library GLB or the licence evidence fails its configured hash;
- the rig profile or sample rate is unknown;
- the compiler lacks either stage, or a stage does not read the request
  version.

Feet, speeds and events are labelled "declared", not measured.

**Spans and transitions.** A plan holds one to four spans, in start order.
Each consecutive pair must overlap by 1 to round(0.5 s × fps) frames, which
is 12 at 24 fps. The planner refuses, naming the pair ("Spans 1 and 2
(Idle → Reach): …"):
- a gap;
- an exact touch;
- an overlap that is too long;
- a nested span;
- a declared foot mismatch.

The held contact must lie wholly inside one span that aims at an anchor, and
outside both of its blends. Performance events must keep the order of the
library's declared events. The checked plan is stored with the attempt. RAC
has no multi-clip assembly, so the compiler runs only the span that holds
the contact. The panel and the attempt both say so: "The compiler makes one
clip per attempt…".

**Owned attempt.** Migration `20261217-motion-candidates-v36` adds the
`MotionCandidates` table, takes a pre-migration backup and is filtered per
project.
- The browser posts IDs, frames and numbers only.
- The server freezes both RAC requests into
  `{dataRoot}/motion-candidates/{id}/` and persists the attempt, its two
  request ids and its frozen inputs as Queued. Only then does it signal the
  runner.
- The runner runs `animation-recipe`, then `interaction-candidate`.
- A stale scene version or performance revision returns 409.
- The same idempotency key with the same body returns the same attempt; with
  another body it returns 409.
- A missing compiler or stage returns 503, and nothing is queued.

**Validate and compare.** The recipe receipt is checked for:
- schema, operation, contract version and request id;
- the recipe hash;
- the library and licence hashes;
- the clip's rate;
- the skeleton (bone count, and UE-local cm with Z up);
- human_approved false.

The candidate receipt is checked for:
- schema, contract version and request id;
- the request, recipe and output hashes;
- the bone count;
- units (UE-local cm Z up, and glTF metres +Y up);
- the clip, the source rate and no retiming;
- the contact interval;
- every sent event on the performance's own frame, in order, at the
  performance rate;
- only_chain_changed, with no other bones changed;
- model_preserved;
- human_approved false.

Only then is the GLB imported, through the existing content-addressed model
import. The content hash must equal the receipt's output hash, and the clip
must be in the file. A compiler refusal is stored as Refused, with RAC's own
reason.

**Restart.** On startup a Queued attempt becomes Interrupted ("Nothing was
sent"). A Running attempt is adopted exactly once, and only if its own
`candidate/receipt.json` and `candidate.glb` exist and the receipt's request
id is the attempt's own. Otherwise it is Interrupted. Nothing is resubmitted
automatically. Staleness compares the frozen inputs (actor, prop, contact,
events, rate) with the scene now. A stale result is kept and flagged; it
cannot be approved into use.

**Review.**
- Approve or reject; rejecting needs a note.
- A decision is final; a second one returns 409. The approved clip and its
  receipt never change.
- One local correction makes attempt N+1 with `correctionOf` set. Only a
  rejected or refused attempt can be corrected, and only once. The correction
  nudges the anchor (cm, actor space with Z up, at most 200 per axis) or the
  drift tolerance (1–50 mm), not both.
- Approving binds nothing. "Use in performance" saves a new scene version (the
  actor's clip binding is now the approved clip) and a new performance
  revision ("Motion candidate N"). Both are written in one transaction against
  the versions the artist read, and the step is idempotent.

**Manual UI.** The Motion candidate panel sits under the Performance panel in
the Motion inspector. It opens on demand. Its controls are native buttons,
selects and inputs, keyboard reachable and at least 40 px high. The e2e
approves from the keyboard on the desktop and taps everything on the tablet.

#### Evidence

| Check | Result | Where |
| --- | --- | --- |
| Focused backend `DirectedPerformanceP04` | 25 passed (15 methods; the receipt theory has 11 cases); the real-compiler fact skips without its variables | `logs/focused-2.log` |
| Full backend suite, once (at `71c3519`; the backend was unchanged after it except for `82d29a3`, whose P04 class passed 25 of 25 in the sabotage reruns) | 696 passed, 1 skipped (the opt-in real-compiler fact), 0 failed, 697 in all, 3 m 10 s | `logs/full-backend.log` |
| Release build with `--warnaserror` | 0 new warnings. One existing CA1861 in `DirectedPerformanceP01PlaybackTests.cs:106` (inherited from P01) fails `--warnaserror` | see finding 4 |
| `npm --prefix src/storyboard-studio-web run check` | typecheck, lint and format pass; 215 of 215 unit tests | `logs/web-check-4.log` |
| E2E P04, desktop and tablet, port 5188 | 2 passed | `logs/e2e-p04-final.log` (2 passed at HEAD), `logs/e2e-p04-p02-p01-2.log`, `screens/` |
| E2E specs that share the stub or the viewer | 31 passed and 1 failed before the fix (P02 tablet; finding 3). After the fix, P01, P02 and P04 passed 6 of 6, and P02 tablet repeated 5 times: 5 passed. At `82d29a3`, the final P04 journey passed 2 of 2 | `logs/e2e-affected-1.log`, `logs/e2e-p02-tablet-*.log` |
| Opt-in real-compiler check | passed in 2 m 21 s (describe 6.3 s; attempts 50.2 s, 28.7 s refused, 47.2 s) | `real-compiler/`, `logs/real-compiler-2.log` |
| Public release audit | passed for tracked and untracked candidate files | `logs/public-release-audit.log` |
| Sabotage sweep (`python -I`) | Server: 21 of 21 caught, each by an xUnit assertion, at `82d29a3`; the exact bytes were restored each time and P04 reran at 25 of 25. E2E: 4 of 4 caught by Playwright `expect` assertions; restored, the desktop journey passed. See "Sabotage" below for the first sweep | `sabotage-server.json`, `sabotage-e2e.json` |

##### Real-compiler numbers (RAC `a9d4717`, Blender 5.3 CPU, UAL1 `Interact`)

HALL-010 was laid out as in the P03-equivalent backend test, with the
library's own character as the actor:
- actor at [1, 0, 2], turned a quarter about Y;
- door at [1.5, 0, 1.9];
- handle at local [0.042, 1.2759, 0.043];
- the left hand held from frame 42 to 60.

Framewright computed the anchor at [14.2, 54.3, 127.59] cm with surface
normal [0, -1, 0]. Both match P03's request. The plan was Idle 0–30 then
Reach 27–75, so `clip_start_frame` was 27.

| Attempt | Outcome | Baseline drift / penetration | Candidate drift / penetration |
| --- | --- | --- | --- |
| 1 | Completed in 50.2 s; 53 bones, only the chain changed, model preserved | 311.476 / 19.469 mm, fails | 0.039 / 0.042 mm, holds |
| 2 (anchor +150 cm in Y) | Refused in 28.7 s: "anchor door.handle is out of reach of left_palm: unreachable contact at 0.5333s; adjust pelvis/target first. The shoulder end of the chain is 205.9-207.9 cm from the anchor during the contact; the limb reaches 54.7 cm. Move the anchor, the actor or the pose first." | — | — |
| 3 (corrected back) | Completed in 47.2 s; same candidate bytes as attempt 1 (`b0ba2449…`), imported once and deduplicated | 311.476 / 19.469 mm | 0.039 / 0.042 mm |

Grip, knock and release landed on frames 42, 48 and 60. The rear foot plant
(82) is reported as outside the compiled span.

#### Sabotage

Run with `python -I sabotage.py <clone> server|e2e`. Each case breaks one
guard and runs the tests that should notice. Afterwards it restores the exact
bytes (checked by SHA-256) and finally reruns the group.

##### Final server sweep, at `82d29a3`

All 21 cases were caught by an xUnit assertion:

- a stale scene version;
- one key with another body;
- one key twice;
- receipt checks: the request id, the output hash, an event frame, bones
  outside the chain, and a human-approval claim;
- a decision changed;
- a rejection without a note;
- a second correction;
- a queued attempt left queued at restart (`Assert.Fail`: "Attempt 3 is
  still Queued");
- another request's receipt adopted;
- a second delivery imported again;
- a gap between spans;
- a hold across a blend;
- an unapproved attempt used;
- a missing interaction stage;
- glTF axes sent;
- an upgrade without the table;
- a project filter removed.

Afterwards P04 passed 25 of 25.

##### The first sweep, at `71c3519`, kept for honesty

- 20 cases were caught and 1 was missed.
- The miss was the rejection-note case. My script ran the wrong test; the
  check lives in `ACorrectionChangesOneLocalThing…`. With the right filter, it
  is caught.
- Three catches were not assertion failures:
  - The stage case crashed with a 500, because my sabotage left a null. It
    was reworked to stop checking the stage.
  - The upgrade case surfaced as a 500 on the first request. The test now
    asserts the table and its indexes.
  - The queued case was a `TimeoutException` from the wait loop. The wait
    helpers now end in `Assert.Fail`.
- These are commit `82d29a3`. Files: `sabotage-server-1.json`,
  `sabotage-server-rerun-1..3.json`, `logs/sabotage-output/`.

##### E2E, desktop P04 journey

All 4 cases were caught by an `expect`:

- An edited plan keeps its verdict: the verdict stays visible.
- Reject without a note: Reject is enabled.
- A correction that sends nothing: attempt 2 never completes.
- Use does not refresh the scene: "In performance revision 2." never
  appears.

Restored, the journey passed (`sabotage-e2e.json`).

#### Findings

1. **A real RAC candidate cannot be put into use yet. This blocks P04
   VERIFIED, and RAC owns the fix.** Framewright's existing scene-binding
   rules refuse the candidate's clip for two independent reasons:
   - The clip animates the armature node `Rig`, with three constant identity
     channels, so the scene says "That clip moves bones this object's skeleton
     does not have, starting with Rig."
   - The candidate's rest transforms differ from the library's by up to
     2.3e-6 (DEF-thigh.R scale), so the `rac-skeleton-v1` fingerprint differs
     at 1e-6 quantisation: actor `fd3fee67…`, candidate `eea43602…`.

   The real check asserts that this refusal leaves the scene, the performance
   and the attempt untouched. I did not loosen Framewright's skeleton identity
   rules. RAC's candidate export should keep the source skeleton's rest
   transforms exactly and should not key the armature object.
2. **"Use in performance" plays the clip from frame 0.** P02 has exactly one
   span, equal to the actor's clip binding, and a binding has no delay. The
   compiler places the hold from `clip_start_frame` (27 in HALL-010), so the
   used clip's beats land 27 frames early. The panel says this next to the
   button. Honouring the offset needs a span or binding start offset in a
   later performance version.
3. **The first panel version made P02's tablet journey flaky.** P02 failed in
   2 of 4 runs, against 5 of 5 passes at `9063e56`. Each actor selection and
   each scene save made `GET /api/motion-library` start the compiler (about
   2 s with the stand-in, about 6 s with RAC). That widened a race already in
   P02's spec: a reload followed 167 ms later by a navigation, which WebKit
   logs as a cancelled `/api/studio` fetch. The fix is in the product: the
   panel opens on demand and describes the compiler once per opening. P02's
   spec still contains the race.
4. **The Release `--warnaserror` build already failed.** CA1861 in
   `DirectedPerformanceP01PlaybackTests.cs:106` (from P01) breaks
   `scripts/verify.ps1`'s Release build at the baseline too. P04 adds no
   warnings. I fixed the six analyzer warnings P04 had introduced.

#### Not done

- No browser journey with a real compiler, and no live "use" of a real
  candidate (finding 1).
- No OS-process restart under a browser journey. Restart reconciliation is
  proven by hosting the application again on the same data root in backend
  tests, and by a browser reload in the e2e.
- No human review of the motion, the panel or the screenshots. AI inspection
  of the screenshots only.
- No multi-span assembly (RAC has none). Approach and look do not yet aim at a
  point when compiled; only the contact span is compiled.
- `scripts/verify.ps1` was not run, because of finding 4 and to keep within
  the offline and installation rules (it runs `npm ci`).
- The stand-in's `e2e-compiler-stub.sh` forwards to the same PowerShell. It
  was exercised only on Windows.

### P04 results, continuous performance · one assembled clip from the whole plan

Recorded on 18 December 2026.

**Run record.** Two repositories, kept separate.

- **RAC.** Branch `feat/directed-performance-sequence` in its own scratch clone
  (`scratchpad\rac-seq`), on `2a9e9cc`. Commits `e778a48` (stage
  `animation-sequence`, module, request schema, tests) and `d5994b2` (docs).
- **Framewright.** Branch `feat/directed-performance-sequence` in its own
  scratch clone (`scratchpad\p04seq`), cut from `origin/feat/directed-performance`
  at `f29e0bf`. Commits: `fc2eedb` (server, contracts and backend tests), `bca5501` (panel, stand-in compiler and journeys) and `3884a33` (the real-compiler fact).

Evidence (logs, chain outputs, real-compiler output, screens and sabotage
results) is in `scratchpad\sequence-evidence\`; names below are relative to
it. .NET 10.0.203, Node 22.15.0, Playwright 1.64.1, Python 3.12.7,
pytest 9.0.3, ruff 0.16.5, Blender 5.3 in background mode on the CPU. The
packages were restored offline from the local NuGet cache. No GPU, network,
credentials or provider calls.

#### What it adds

The gap this closes: P04 planned up to four spans with checked transitions
but compiled only the span that held the contact, and "Use in performance"
played that clip from frame 0. On HALL-010 (Idle 0–30, then Reach 27–75)
every beat therefore landed 27 frames early, and nothing before or after the
reach was animated.

**RAC: stage `animation-sequence`.** It reads
`reference-asset-compiler.animation-sequence-request.v1`:
- a request id;
- an inspected recipe `{path, sha256}` that binds every clip of the plan;
- the rate, which must equal the recipe's own (version 1 never retimes);
- ordered spans `{id, action, clip, source_in_frame, source_out_frame,
  start_frame, blend_in_frames}`;
- the root policy: `in_place`, or `root_driven` with travel and heading
  carried on in the ground plane;
- the feet to measure;
- events per span, in source seconds;
- the output clip name.

The plan rules are checked before anything is read or Blender starts, and a
broken plan is refused by name:
- the first span has no blend;
- each later span blends in over exactly its overlap with the one before;
- an overlap is 1 to round(0.5 s × fps) frames;
- no gap, exact touch or nesting;
- no frame blends three spans;
- events must lie inside their span.

The stage copies each span's own frames exactly outside its blends. Inside a
blend it uses a smoothstep weight, lerps translation and slerps rotation on
the shorter arc, bone by bone, and rounds as the native binder does. Then it
measures every hand-over:
- the pose gap where the blend starts and ends;
- the worst joint velocity jump in the blend, beside the worst the two source
  clips reach on their own;
- the slide of each foot planted in both clips;
- the root's position and heading gaps.

A hand-over beyond tolerance is refused, naming the pair and the number, and
nothing is written. On success the stage:
- exports through the existing route, reopening the GLB and FBX;
- checks that the GLB keeps the library skeleton exactly
  (`skeleton_identity`, with no animated non-joints);
- writes a new inspected `animation-recipe.v1` that binds the assembled clip,
  so `interaction-candidate` consumes it unchanged with `clip_start_frame` 0;
- writes `animation-sequence-receipt.v1`, with the hashes, the spans as
  placed, the events in output frames, every measurement, the round trips and
  `human_approved: false`.

Attempt folders are kept. The schema file is kept in step by a test.
Reference: RAC `docs/ANIMATION_SEQUENCE.md`, and section 17 of
`docs/BROWSER_STUDIO_CONTRACT.md`.

**Framewright: P04 compiles the whole plan.** The compiler is feature-detected.
When `rac run-stage --list` offers `animation-sequence` reading v1, an
attempt runs recipe → sequence → interaction:
- The recipe binds every distinct clip of the plan, sampled at the
  performance's rate (24), not the library's (30), and carries no events.
- The sequence request places every span from frame 0. Each beat goes in the
  source seconds of the span that plays it. The root is `root_driven` when any
  span declares travel. The feet come from the rig: UAL1 `DEF-foot`/`DEF-toe`,
  the fixture figure `LeftFoot`/`RightFoot`.
- `interaction-candidate` holds the contact on "Directed performance" at
  `clip_start_frame` 0.

The planner, in assemble mode, also asks that:
- the plan start at frame 0 (an Idle can fill the wait);
- every span start on a whole source frame.

It refuses three actions in one frame in both modes, and notes "After frame N
the actor holds the plan's last pose."

The sequence receipt is validated before the contact is asked for:
- schema, operation, contract version and request id;
- the request hash, the input recipe hash, and the output recipe hash
  (`recipe` and `outputs.recipe`);
- the clip and the rate, no retiming, and `start_frame` 0;
- the plan's total frames, and every span placed;
- every beat on the performance's own frame;
- the skeleton kept exactly, with no animated non-joints;
- the GLB and FBX round trips;
- one passed hand-over per pair, and the overall pass;
- `human_approved` false.

A failed check stops the attempt before the contact is asked for. It is read
again from disk at delivery and on adoption after a restart. The measured
hand-overs are stored with the result (`MotionSequenceSummary`). The Motion
candidate panel shows them under the contact numbers, one small table per
hand-over: pose gap, velocity jump with its joint and frame beside the
sources' worst and the limit, feet, root, and verdict. Using an approved
assembled clip binds it from performance frame 0, so every beat plays on its
own frame. No offset was needed, and so no versioned binding change was made.

Without the stage (or with it unavailable, or reading another version), the
panel and the attempt say so ("This compiler has no animation-sequence stage,
so it cannot assemble the whole plan.") followed by the old note, and an
attempt compiles the contact span exactly as before. A correction keeps its
attempt's mode. A correction of an assembled attempt is refused (503, nothing
queued) when the compiler can no longer assemble.

Every existing guard is kept: owned attempts, freezing before dispatch,
reconciliation after a restart without resubmitting, final decisions, one
correction, idempotent Use, and project scoping. The new frozen and result
fields are optional members of JSON text columns. No schema migration is
needed, records are not rewritten, and an attempt frozen before this change
reads exactly as it did (tested by stripping the fields from a stored record).
The stand-in compiler answers `animation-sequence` with fixed plausible
numbers from the UAL1 chain proof. `FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1` leaves
the stage out, for the opt-in fallback journey.

#### Evidence

| Check | Result | Where |
| --- | --- | --- |
| RAC suite at `2a9e9cc` (baseline) | 1609 passed, 62 skipped, 217 subtests, 430 s | `logs/rac-suite-baseline-2a9e9cc.log` |
| RAC `tests/test_animation_sequence.py` | 70 passed (61 at first; nine more written for the round-1 misses) | `logs/rac-sabotage-round*.log` (each case reruns the file) |
| RAC whole suite, final tree | exit 0; 1679 passed, 62 skipped, 0 failed (1609 + 70 new). The run printed progress characters but no summary line (`-q` on top of the configured `-q`), so these counts come from the progress characters | `logs/rac-suite-final.log` |
| RAC `ruff check .` and `scripts/check_stage_syntax.py` | All checks passed; 463 stage files parsed, 0 failed | `logs/rac-ruff-syntax-final.log` |
| RAC chain on CC0 UAL1, Blender 5.3 CPU | recipe → sequence (HALL-010, three spans) → interaction holds; a cut plan is refused with no output; see below | `chain/`, `chain/summary.json` |
| RAC sabotage (`py -3.12 -I tools/rac_sabotage.py`) | Round 1: 54 of 63 caught, 9 missed, 0 invalid. Tests were strengthened. Round 2: 8 of the 9 caught. Round 3: the last (shortest arc) caught. 63 of 63 caught in all, with the exact bytes restored each time | `rac/sabotage-round1.json`, `-round2.json`, `-round3.json` |
| Framewright focused backend (`DirectedPerformanceP04`) | 54 of 54 (`DirectedPerformanceP04SequenceTests` and `DirectedPerformanceP04MotionCandidateTests`), on the committed tree after each sabotage sweep. The opt-in real-compiler fact is run separately (below) | `logs/fw-sabotage-server.log`, `logs/fw-sabotage-server-round2.log` ("restored") |
| Full backend suite, once (at the final source tree) | 757 passed, 1 skipped (the opt-in real-compiler fact), 0 failed, 758 in all, 4 m 37 s | `logs/fw-full-backend.log` |
| Release build `--warnaserror` (`-t:Rebuild`) | 0 warnings, 0 errors. A first run caught xUnit2029 in the new real-compiler assertion, which was fixed | `logs/fw-release-build.log` |
| `npm --prefix src/storyboard-studio-web run check` | typecheck, lint and format pass; 227 of 227 unit tests | `logs/fw-npm-check.log` |
| E2E P04, desktop Chromium and iPad WebKit, port 5192 | 2 passed: desktop and tablet, at the final tree. The two skipped are the fallback spec, which skips unless its variable is set | `logs/fw-e2e-p04-run3.log` (run 1 failed on the stand-in bug in finding 4; run 2 passed before the layout fix in finding 3), `e2e/` |
| E2E P04 fallback (opt-in, `FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1`), desktop and iPad | 2 passed. "This compiler has no animation-sequence stage, so it cannot assemble the whole plan." is shown, and the attempt compiles "the span that holds the contact" | `logs/fw-e2e-p04-fallback-run2.log`, `e2e/p04-fallback-*.png` |
| Opt-in real-compiler fact against `rac-seq`, Blender CPU | Run 1 failed on one assertion: the library baseline is 311.4755 mm on the 24 fps grid, not P03's 311.476 at 30 fps (finding 2). The assertion was pinned at four decimals. Run 2 passed in 1 m 36 s: three attempts, then a successful Use with the beats on 42, 48 and 60; see below | `logs/fw-real-compiler-run1.log`, `logs/fw-real-compiler-run2.log`, `real-compiler/` |
| Public release audit | passed for tracked and untracked candidate files | `logs/fw-public-release-audit.log` |
| Framewright sabotage (`py -3.12 -I tools/fw_sabotage.py`) | Server: 29 cases. Round 1: 27 caught, 1 invalid, 1 missed (an equivalent mutant). Round 2: 2 of 2 caught. E2E: 5 cases. Round 1: 4 caught, 1 invalid. Round 2: 1 of 1 caught. Exact bytes were restored every time, and the restored tree passes. See Sabotage below | `fw/sabotage-server.json`, `fw/sabotage-server-round2.json`, `fw/sabotage-e2e.json`, `fw/sabotage-e2e-round2.json`, `fw/fw-sabotage-output/` |

##### The RAC chain on UAL1 (`rac-seq`, Blender 5.3 CPU, 24 fps)

| Step | Result |
| --- | --- |
| Recipe (Idle_Loop, Interact at 24/1) | inspected; 15.3 s |
| Sequence HALL-010: Idle 0–30, Reach 27–75 (blend 3) | 76 frames in 11.2 s. Outside the blend every frame equals its source (seams 0). Idle → Reach: pose gap 6.47 cm at the blend start (DEF-f_index.02.L) and 9.96 cm at its end; velocity jump 61.5 cm/s (DEF-f_index.01.L, frame 28), where the sources reach 37.5 and the limit is 150; four feet planted in both, slide ≤ 0.00026 cm; root gaps 0. GLB round trip 0.00018 cm / 0.0002°, FBX 0.00022 cm / 0.0012°. Skeleton identical (53 joints, fingerprint `fd3fee67…`, no animated non-joints); the armature object is not keyed |
| Sequence, three spans: Idle 0–30, Reach 27–75, Idle 72–110 | 111 frames in 11.8 s. Second hand-over: pose gap 8.05 / 7.55 cm, velocity jump 48.9 cm/s against the sources' 11.4, feet slide ≤ 0.00009 cm |
| A cut: Reach from its source frame 10, blended over 1 frame | refused in 0.7 s: "transition 1->2 (span-1-idle -> span-2-reach, idle -> reach): worst joint velocity jump 1666.8 cm/s (DEF-f_index.03.L, frame 29) exceeds the 150 cm/s limit and the 150.7 cm/s the clips reach themselves". No output or receipt written |
| Interaction on the HALL-010 clip (`clip_start_frame` 0) | holds: drift 0.0676 mm, penetration 0.0851 mm over 37 samples; baseline 311.48 mm (fails). Grip, knock and release on frames 42, 48 and 60. Reopened GLB and FBX at the source rate within 0.001 mm, and at 60 and 120 Hz about 0.065 mm. Only the chain changed; skeleton identical; no non-joint targets |
| Interaction on the three-span clip | the same contact numbers, on the same frames |
| Control: single-span `Interact` at `clip_start_frame` 27, same 24 fps recipe | the same 0.0676 / 0.0851 mm. P03's 0.039 / 0.042 mm was sampled at 30 fps over 46 samples; the difference is the 24 fps grid, not the assembly |
| Determinism: the same request twice | packet, GLB and .blend byte-identical. The recipe differs only in the attempt paths it binds. The FBX differs because Blender's FBX writer stamps its own bytes (an existing export-route behaviour, noted in `ANIMATION_SEQUENCE.md`) |

##### The real-compiler fact (Framewright's own gateway → `rac-seq`, UAL1)

HALL-010 is laid out as in P04's real-compiler check. Framewright computed the
anchor at [14.2, 54.3, 127.59] cm and planned Idle 0–30, then Reach 27–75.
The compiler offered `animation-sequence`, so every attempt was assembled.

| Attempt | Outcome | Baseline drift / penetration | Candidate drift / penetration |
| --- | --- | --- | --- |
| 1 | Completed in 36.4 s: "Directed performance", 76 frames, from frame 0 at 24 fps; 53 bones, only the chain changed, model preserved | 311.4755 / 19.430 mm, fails | 0.0676 / 0.0851 mm, holds |
| 2 (anchor +150 cm in Y) | Refused in 20.8 s: "anchor door.handle is out of reach of left_palm: unreachable contact at 1.6667s; …the limb reaches 54.7 cm. Move the anchor, the actor or the pose first." | — | — |
| 3 (correction of 2, anchor back) | Completed in 30.1 s; the same clip content hash as attempt 1 (`e63d63ce…`) | 311.4755 / 19.430 mm | 0.0676 / 0.0851 mm |

The measured hand-over (Idle → Reach, frames 27–30) matched the chain proof
exactly. Grip, knock and release were placed on frames 42, 48 and 60. The
rear foot plant (82) is reported as outside the plan.

**Use in performance answered 200.** The performance became revision 2, with
one span: "Directed performance" from frame 0, source in 0. The beats stayed
on 42, 48, 60 and 82, and the actor's binding plays the clip from 0. The
candidate's skeleton fingerprint equals the actor's (`fd3fee67…`), and its
clip targets only skeleton bones. This is the first used real candidate; P04
was blocked on it before `2a9e9cc`. Measured with the CC0 UAL1 character as
its own actor; no human has looked at the motion.

#### Sabotage

Each case swaps one exact snippet in one file. It then runs the tests that
should notice, restores the exact bytes (checked by hash) and records CAUGHT,
MISSED or INVALID. A build error is INVALID, never CAUGHT. After each sweep
the restored tree is run again.

**RAC** (`tools/rac_sabotage.py`, `tests/test_animation_sequence.py`): 63
cases.
- Round 1: 54 caught, 9 missed.
- The tests were strengthened for each miss:
  - nesting with an equal end;
  - a blend that is not the overlap;
  - rounding as the native binder rounds;
  - an event in a span that starts into its clip;
  - the shorter arc when a clip stores the other quaternion sign;
  - a planted foot that swings out and back within the blend;
  - in-place roots that face apart;
  - the seam guard;
  - an export that does not reopen.
- Round 2 caught 8 of the 9. The first shortest-arc test negated identical
  rotations, so it could not tell the arcs apart. It was rewritten to compare
  turned clips stored with either sign, and round 3 caught it.
- In all, 63 of 63 caught.

**Framewright, server** (`fw_sabotage.py … server`): 29 cases against the
P04 backend classes.
- Sequence receipt checks (14): request id; input recipe; output recipe;
  rate; retiming; start frame; span placement; beat frame; skeleton; export
  round trips; a failed hand-over; missing hand-overs; human approval; the
  wider root gap.
- Feature detection and corrections (4): a compiler without the stage said to
  assemble; a stage reading another version used anyway; a correction that
  follows the compiler instead of its attempt; an assembled attempt corrected
  without assembly.
- The run (2): the sequence stage skipped; delivery not re-reading the
  sequence receipt.
- Requests (5): the clip placed at the contact span; the recipe at the
  library rate; travel not carried on; a beat timed from the span start
  instead of its source in-point; feet not sent.
- Planner (3): a plan starting after frame 0; a span between source frames;
  three actions in one frame.
- Old records (1): a single-span record read as assembled.

Round 1 caught 27.
- One case was INVALID: its request-id pattern also matched the interaction
  receipt's identical lines, so it was made unique.
- One was MISSED, and it is an equivalent mutant: `Assembled => RecipeClips
  is not null`. The two fields are written together, so no test can tell
  them apart. An older record carries neither, exactly like a single-span
  attempt made now. It was replaced by a mutant that reads every
  single-span record as assembled.

Round 2 caught both. The old-record mutant was caught by
`ASingleSpanAttemptRecordedBeforeAssemblyReadsAsItAlwaysDid` failing with an
exception while reading the record, not by an assertion. The restored tree
passes 54 of 54.

**Framewright, browser** (`fw_sabotage.py … e2e`, desktop journey, port
5192): 5 cases.
- The check not asked to assemble;
- the hand-overs not shown;
- the Use note keeping the old offset warning;
- the first plan starting at the reach;
- the stand-in placing beats from the span start.

Round 1 caught 4. Deleting the hand-over render left its component unused,
so the build refused it (INVALID). Round 2 hid the table behind an
impossible condition instead, and it was caught (`motion-sequence` not
found). The restored journey passes.

#### Findings

1. **Review of RAC `2a9e9cc`: no defect found.** The fix keeps the library
   skeleton exactly, and the identity check passed on every assembled export
   and candidate here. One scope limit: `glb_rest_pose` restores only the first
   skin. That is enough for UAL1, which has one skin; a library with several
   skins would need more.
2. **The baseline moved by 0.0006 mm.** Sampling the assembled clip on the
   performance's 24 fps grid changes the baseline from 311.4761 mm to
   311.4755 mm, and the candidate from 0.039 / 0.042 to 0.0676 / 0.0851 mm.
   The single-span control at 24 fps measures the same, so this is the grid,
   not the assembly. The real-compiler fact pins the 24 fps value to four
   decimals.
3. **The first hand-over table did not fit.** A six-column table under the
   contact numbers widened the inspector past its column on the desktop (seen
   in the run-1 screenshot). It is now one two-column table per hand-over, and
   the journey asserts that the attempt's content is no wider than the
   attempt, on both devices.
4. **The stand-in had a PowerShell precedence bug.** In
   `@($a, $b + $c)` the comma binds first. It was caught by the first e2e run
   ("The compiler's stage report could not be read as JSON."), reproduced
   outside the app (`tools/stub_smoke.py`), and fixed with parentheses.
5. **A correction's mode comes only from this actor's own attempt.** An
   attempt named from another actor is still refused, as before; it no longer
   decides how the plan is checked first.
6. **Describing the compiler now comes before the plan check** in Create,
   because its offer decides the plan rules. A request with a broken plan
   therefore also starts one `run-stage --list`, about 5 s with the real
   compiler. Errors are reported in the same order as before.

#### Not run, and limits

- **No human evidence.** Nobody has looked at the assembled motion or the
  panel; AI inspection of the screenshots is not acceptance.
- **The stand-in's hand-overs are fixed numbers, not a blend.** The real
  measurements come only from `rac-seq` (the chain proof and the opt-in fact).
- **The FBX export is not byte-deterministic.** The FBX writer stamps its own
  bytes. The packet, GLB and .blend are.
- **Version 1 does not retime.** The library must be resampled at the
  performance's rate, which the recipe stage does.
- Not exercised against a real compiler: `root_driven` travel, and a plan
  whose spans start into their clips. Both are covered by RAC unit tests on a
  fixture figure and by Framewright tests with the double.
- G02 (game export) and V02 are not started here. V02's first blocker, an
  approved candidate in use, is now unblocked on the engineering side; it
  still needs the artist's approval.

### P05 results · proposals for one actor and range

Recorded on 17 December 2026.

**Run record (2026-12-17).**
- **Code tested:** branch `feat/directed-performance-p05` in its own plain clone, cut from `9063e56` ("merge: P02 performances into V01a for P04"). Commits `76a2237` (server and backend tests) and `641826d` (web, unit and e2e). The artist's checkout and its uncommitted edits on `feat/blockout-to-frame` were not touched. P04's output is **not** in this base (see dependency impact below). Merged into the integration branch `feat/directed-performance` as `6f415d4`, after V01b; both migrations (v35 hosted video, v37 proposals) kept in order. After that merge: focused backend (directed performance, portable project, migration, MCP, Meta Muse, hosted) 117 passed of 117, `npm run check` 227 passed, 0 failed. P04 was merged after it (`4dc9e9f`): the same suites, now with motion candidates, pass 186 of 186 run (1 opt-in skip), and proposals still cannot change spans, so an agent cannot alter a span that P04's Use in performance wrote. A Use writes a new revision, which makes any pending proposal for that actor stale, as for any other save.
- **Tools, packages and isolation:** .NET 10.0.203, Node 22.15.0, Playwright 1.64.1, ModelContextProtocol.AspNetCore 2.2.0. `node_modules` is the real checkout's, through a junction; nothing was installed or downloaded (`dotnet restore` was satisfied from the local NuGet cache with every proxy pointed at a closed port). Every browser run used its own server on port 5186 and its own temporary data root. No credential, provider, GPU, login or ComfyUI queue was touched; every outbound proxy pointed at `127.0.0.1:9`, and the journey asserts that no request left the loopback host.
- **Fixtures:** no new committed fixtures. HALL-010 is built through the ordinary routes from `rigged-figure.glb` and `clip-arm-raise.glb`, as in P02: "Hall actor" plays "Step forward"; a door is a box stand-in; revision 1 holds grip 42, knock 48, release 60, rear foot plant 82 at 24 fps over 120 frames and the right hand on the handle from 42 to 60. The browser journey adds a second actor, "Hall extra", so a proposal for the wrong actor is a real possibility rather than an invalid id.

**Decisions.** The goal left these open. They were made in this session without the artist and can be revisited.

1. **A proposal is a record of its own, not a revision.** `ScenePerformanceProposals` (migration `20261217-performance-proposals-v37`, with the usual pre-migration backup; v35 and v36 are left to other branches) holds the project, scene, actor instance, base scene version, base revision, base payload hash and the base payload itself, the range, the observed scene time and camera, the origin (`manual`, `mcp`, `webmcp`), the rationale (untrusted text, at most 600 characters), the proposed payload and its hash, the state (Pending, Applied, Rejected, Stale), the stale reason, the applied revision, an idempotency key unique per project, and timestamps. It is filtered to the active project.
2. **The state token is the head's payload hash** (the projection's hash for an actor with only a clip, revision 0). A proposal must also carry the scene version and revision it read. Any of the three moving on is a conflict (`stale_scene` or `stale_context`, retryable).
3. **One staging path for every origin.** `ScenePerformanceProposalService` stages through the checks a save makes, now one shared method (`ScenePerformanceService.CheckChangeAsync`: the clip is still bound, the payload fits the scene, no locked value changes), then the proposal's own rules: something must change; no lock may be put on or taken off; and nothing outside the range may change. Staging writes no revision and no performance row.
4. **The range rule is strict and named.** Range is `[start, end]`, inclusive, inside `0 … max(base, proposed length)`. A beat touches its old and new frame. A contact touches its whole window when what or where it holds changes, and only the frames between each moved edge when just its window moves. The rate, length, clip span, cast and note touch every frame. Every element outside the range is named ("Rear foot plant (frame 82 → 90)").
5. **Agents send change sets, not payloads.** MCP and WebMCP name beats and contacts by id (add, move, rename, re-anchor, retime, remove; at most 16 and 8), laid over the base the proposal is bound to. A contact's model revision is the one the scene holds for the object it names. Agents cannot touch spans, cast, note, length or locks. The manual path stages a full payload from the panel, under the same rules.
6. **The diff is the server's.** Change lines (the same wording as revision history), each beat, contact and span before and after, the locks held both before and after ("preserved"), and whether everything outside the range is unchanged. It is computed on every read from the stored base and proposed payloads. A pending proposal whose base moved on reads as Stale with its reason; reading writes nothing.
7. **Apply is the artist's, writes one revision, and is idempotent.** Only `POST /api/performance-proposals/{id}/apply` applies, and only the panel calls it. It calls `ScenePerformanceService.SaveAsync` with the proposal's base scene version and revision as expected values and the key `performance-proposal:{id:N}`; the decision is written in the same transaction as the revision. Applying again returns the same revision. If the revision exists but the decision was lost, applying records that revision instead of writing a second one or calling it stale. A base that moved on is refused with 409, writes nothing and marks the proposal Stale. The revision's origin is `Proposal (manual|mcp|webmcp)`. Apply approves, renders, dispatches and ships nothing.
8. **Reject writes only the decision.** A rejected proposal cannot be applied (400). An applied proposal cannot be rejected (400, "undo instead"). A stale one can be rejected.
9. **MCP: one read, one stage, nothing else.** `get_performance_context` (read-only) and `propose_performance_change` (ReadOnly=false, Destructive=false, Idempotent=false, OpenWorld=false). There is deliberately no MCP or WebMCP tool that applies or rejects.
10. **WebMCP is bound to what is on screen.** The two browser tools (appended, 14 registered) take the scene from the open workspace and the actor, revision, token and range from the selected actor's Performance panel, which publishes them through the director view. They refuse `no_scene_open`, `wrong_surface`, `unsaved_scene`, `no_actor_selected`, `unsaved_performance`, `wrong_target` (an actor other than the selected one) and `stale_context` (a revision or token no longer on screen; the server checks again against the newest). The range comes from the panel, never from the agent.
11. **The panel.** Under the editor: **Propose instead of saving** (From/To frames, **Fit range to my changes**, an optional why). Below it, **Proposals** for the selected actor, also shown when the actor has no performance yet: origin, range, why, change lines, before/after for beats, contacts and spans, preserved locks, an unchanged-outside line, **Apply as revision N** and **Reject**. A stale proposal shows its reason and "Stale · cannot apply". Apply waits while the panel has unsaved edits or the scene is unsaved. Decided proposals fold under **Decided**. All controls are native buttons and inputs (keyboard reachable; the journey applies one with Enter) and at least 44 px tall on coarse pointers.
12. **Packages and deletion.** The working package carries proposals, decided or not. Import rewrites both payloads to the copy's ids with the same remapping as revisions, recomputes both hashes and keeps `SourcePayloadHash`; a pending proposal whose base was the imported head stays current in the copy and applies there. A package from before P05 imports with none. Deleting a project deletes its proposals. Asset usage does not count a proposal as a use (a proposal can only be applied while its clip and props still validate).
13. **P02's upgrade test was corrected, not weakened.** It simulates a database from before performances by dropping their tables and migration row; it now also drops the proposals table and its row, since such a database has neither. Otherwise its `LIKE 'ScenePerformance%'` count would see the new table in the backup.

**Tests.**
- `DirectedPerformanceP05ProposalTests` (9):
  - Staging: diff and preserved locks (camera, casting), before/after text for a moved beat and a re-anchored contact, no revision and no change to playback; a retried key returns the same proposal; the same key for another change is 409.
  - Refusals, nothing staged: beats and contacts outside the range named (moved, added, removed, retimed, re-held), two at once, note and length; lock on/off, a timing-locked value (also with unlock in the same proposal), a contact on the actor itself, no change, reversed and over-long ranges, an over-long rationale; stale revision, token and scene version (409); the same refusals as envelopes (`out_of_range`, `stale_context` retryable).
  - Apply: one revision equal by hash and change lines to a manual save of the same payload; no job, shot, approval or scene change; applying again and after a lost decision return revision 2 with no second revision; from a clip-only actor it writes revision 1.
  - Stale and reject: a second proposal reads Stale without being written as such; applying it is 409, writes nothing and stores Stale; a newer scene version does the same; reject writes nothing; a rejected one cannot be applied; an applied one cannot be rejected.
  - Another project can neither list, stage, apply, reject nor read context (404 / `scene_not_found`); the row stays scoped.
  - A new host on the same data root lists the same proposals and diff; the working package carries them on new ids and the copy applies one; a pre-P05 package imports with none.
  - A database without the table upgrades with a backup (`framewright-before-20261217-performance-proposals-v37-*.db` + `.sha256`), keeps its two revisions and then stages and applies.
  - Server MCP over its real `/mcp` endpoint with a JSON-RPC test client: exactly the ten expected tools, the two performance tools' annotations, context with token, locks and range, staging with origin `mcp` and no revision, a locked anchor refused (`locked`), a stale context refused.
  - The browser route: context with time, invalid range, a prop instead of an actor; an added contact on a stand-in; a field outside the closed schema is 400; empty, unknown and duplicate change sets refused.
- `unit/performanceProposals.test.ts` (7): the range a change needs (beats, contacts, whole-timeline values), lock changes, range problems, origin, headline, state, preserved-locks line and review order.
- `e2e/directed-performance-p05.spec.ts`, one journey on desktop Chromium and iPad Pro 11 WebKit (taps on the tablet):
  - (a) by hand: move the knock, Fit range (48–50), set 40–64, Propose; the panel stays on revision 1 and the card shows origin, why, before/after, `Keeps every locked value: casting.`; a plant move to 90 is refused by name; a second proposal; Apply is held back by unsaved edits, then applied from the keyboard as revision 2 (`Proposal (manual)`); the other goes Stale and cannot be applied; Reject writes nothing; Undo and a manual Save of the same change store the same hash.
  - (b) synthetic WebMCP client (a `document.modelContext` shim installed by the test, **not** an actual host): 14 tools; context reads revision 5, the panel's 40–64 range and the casting lock; the same change proposed with origin `webmcp` appears in the panel without a reload and, applied, stores the same hash again. Refused: no actor selected; another actor than the selected one (`wrong_target`, nothing staged for it); unsaved panel edits even with a context read just before them; a revision no longer on screen (`stale_context`).
  - (c) a proposal over 76–90 survives a reload; a second page with no `modelContext` at all lists it and applies it as revision 8; no job exists.
  - (d) no browser errors and no request off the loopback host.

**Results (exact).**
- Backend, focused (`DirectedPerformanceP05|DirectedPerformanceP02`): 16 passed, 0 failed (`logs/sabotage-server.log`, restored run).
- Backend, full suite, run 1: 679 passed, 1 failed of 680 (`logs/backend-full-1.log`). The failure is `ProjectInterviewTests.InterviewReportsADeliveryCanvasConsistentWithItsOwnRationale`, its own 10 s client timeout under full-suite load; the four `ProjectInterviewTests` pass alone (`logs/backend-interview-rerun.log`). P05 does not touch that path. Run 2, on the committed tree `641826d`: 680 passed, 0 failed of 680 (`logs/backend-full-2.log`).
- Frontend `npm run check` (typecheck, lint, format, 222 unit tests): passed (`logs/web-check-final.log`).
- Browser: `directed-performance-p05`, `-p02`, `-v01a` and `webmcp` specs on both projects, 24 passed, 0 failed (`logs/e2e-set-final.log`). An earlier run (`logs/e2e-set-1.log`) had 3 failures: two were the WebMCP registration-order assertion (fixed by appending the two tools after the existing twelve), and one was P02 on the tablet failing its console check with WebKit's "Fetch API cannot load …/api/studio due to access control checks" during navigation. That did not recur in two further runs (`logs/e2e-set-2.log`, `logs/e2e-set-final.log`); it is not root-caused and may predate P05.
- `.\scripts\public-release-audit.ps1`: passed (`logs/audit.log`).

**Sabotage sweep** (`sabotage.py`, copied from V01a: one break per case, the tests that should catch it, exact bytes restored and touched; a case is caught only on an assertion failure, and a compile error or busy port is INVALID). 26 of 26 caught.

| Group | Deliberate defect | Result | Caught by |
| --- | --- | --- | --- |
| server | staging ignores a stale revision | CAUGHT | refusals test |
| server | staging ignores a stale state token | CAUGHT | refusals test |
| server | staging skips the range check | CAUGHT | refusals test |
| server | a contact point compared by reference | CAUGHT | staging, stale/reject, browser-route tests |
| server | the shared lock check skipped | CAUGHT | P02 lock test, P05 refusals and MCP tests |
| server | a proposal may lock or unlock | CAUGHT | refusals test |
| server | apply ignores its base revision | CAUGHT | stale/reject test |
| server | a refused apply does not mark the proposal stale | CAUGHT | stale/reject test |
| server | the apply key is not derived from the proposal | CAUGHT | apply test (lost decision) |
| server | reject writes a revision | CAUGHT | stale/reject and restart/package tests |
| server | reject reaches another project | CAUGHT | cross-project test |
| server | the diff omits the preserved locks | CAUGHT | staging and MCP tests |
| server | the MCP propose tool also applies | CAUGHT | MCP test |
| server | the MCP propose tool claims to be read-only | CAUGHT | MCP test |
| server | the upgrade never creates the proposals table | CAUGHT | upgrade test |
| server | the working package leaves proposals behind | CAUGHT | restart/package test |
| web | a moved contact edge counts its whole window | CAUGHT (second sweep) | unit: contact windows |
| web | an unknown origin is passed off as the artist | CAUGHT | unit: labels |
| web | a stale proposal sorts before a waiting one | CAUGHT | unit: review order |
| web | a range may run past the performance | CAUGHT | unit: range problems |
| e2e | the browser tool proposes for an actor not selected | CAUGHT | journey: `wrong_target` |
| e2e | the browser tool proposes over unsaved edits | CAUGHT (second sweep) | journey: `unsaved_performance` |
| e2e | the browser tool ignores the panel's range | CAUGHT | journey: assisted range 40–64 |
| e2e | a staged proposal does not reach the panel until a reload | CAUGHT (second sweep) | journey: card appears |
| e2e | a stale proposal can still be applied | CAUGHT (second sweep) | journey: Apply disabled |
| e2e | the panel stages over the whole performance, not the artist's range | CAUGHT | journey: manual range 40–64 |

Notes on the sweep, so the totals are not overstated:
- First web sweep: "a moved contact edge counts its whole window" was **MISSED**. The unit test only moved an end edge, or both. A start-only case was added (`[42, 44]`), and the second sweep caught it (`sabotage-web.json`).
- First e2e sweep: two sabotages did not compile (TypeScript), and the harness recorded them as INVALID, not caught. They were rewritten to compile and caught in the second sweep (`sabotage-e2e-retry.json`). "Proposes over unsaved edits" was caught in the first sweep only because the journey's call carried an older token (it failed with `stale_context`); the step now uses a token read just before the edits, so without the guard it would really stage, and the second sweep caught it for that reason.
- Every case was restored byte for byte and the focused suite passed after each group (`restored` rows). The tree is clean at `641826d`.

**Evidence** (all under `scratchpad\p05-evidence\`):
- `logs\` — baseline P02 run, focused and full backend runs, interview rerun, web checks, every e2e run, sabotage logs, audit.
- `screens\` — `p05-manual-staged`, `p05-applied-and-stale`, `p05-agent-proposal`, `p05-reconnected-without-webmcp`, each `-desktop.png` and `-tablet.png` (from the final run).
- `sabotage.py`, `sabotage-server.json`, `sabotage-web.json`, `sabotage-e2e.json`, `sabotage-e2e-retry.json`.
- `commit1.txt`, `commit2.txt` — the commit messages.

**Not run, and why.**
- **Actual-host check: not run.** No real MCP or WebMCP host is configured on this workstation and login flows were not authorized. The server MCP evidence is an in-process JSON-RPC client against the real `/mcp` endpoint; the browser evidence is a test-installed `document.modelContext` shim. Neither proves a real host discovers the tools, shows the context or reconnects. This is the open half of the exit criterion "Real host and manual paths produce equivalent saved state".
- `.\scripts\verify.ps1` (full gate): not run, because it reinstalls dependencies and `node_modules` here is a junction to the artist's checkout. Its parts that apply were run individually (backend suite, `npm run check`, audit), but not the whole Playwright suite: only the P05, P02, V01a and WebMCP specs.
- Human acceptance of the panel, physical stylus, packaged runtime: not run. AI inspection of the screenshots is not human acceptance.
- Old-schema migration uses the current schema with the new table and migration row removed, as P02 did; no database written by a v35/v36 branch was available.

**Dependency impact.**
- P05's row depends on P04, which is not in this base. P05 does not use P04's action spans: agents change beats and contacts only, and the single span must still equal the clip binding. When P04 lands (it reserves v36), rebase P05 onto it, re-run the migration chain and the P05/P02 suites, and decide whether proposals may change P04's action spans (the range rule already treats any span change as touching every frame).
- P06 may build on the contract (shared service, routes, tools, panel) but not on actual-host behaviour until it is checked.

**Checkpoint and next action.** Two local commits on `feat/directed-performance-p05` (`76a2237`, `641826d`); nothing pushed. Next: an authorized actual-host check (a real MCP client on `/mcp`, and a browser exposing WebMCP) for discovery, context on screen, a proposal reviewed in the panel and reconnect; then rebase onto P04 and repeat the evidence.

**Commands** (from the repository root unless noted; every command with `HTTP_PROXY`/`HTTPS_PROXY=http://127.0.0.1:9`, `NO_PROXY=localhost,127.0.0.1,::1`):
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore --filter "FullyQualifiedName~DirectedPerformanceP05|FullyQualifiedName~DirectedPerformanceP02"`
- `dotnet test tests/StoryboardStudio.Api.Tests/StoryboardStudio.Api.Tests.csproj --no-restore`
- `npm --prefix src/storyboard-studio-web run check`
- `npx playwright test e2e/directed-performance-p05.spec.ts e2e/directed-performance-p02.spec.ts e2e/directed-performance-v01a.spec.ts e2e/webmcp.spec.ts`, from `src/storyboard-studio-web`, with `STUDIO_E2E_PORT=5186` (and `P05_EVIDENCE_DIR` to copy screenshots)
- `.\scripts\public-release-audit.ps1`
- `python -I sabotage.py <clone> server|web|e2e|e2e-retry`

### G02 results, game side · a motion package in an Unreal sandbox

**Contract-verified parts:** the package format and its refusals; the skeleton, reference pose, root motion, curve and event round trip after a fresh reload; the reimport rules; the firing rule; and in-engine movement, warping, contact IK, exits, crossover and repeat at 30, 60 and 120 Hz, headless. **Run for real:** one CPU-only cook with `-nullrhi`. **Not started:** a cooked playtest, a performance trace, a human verdict.

#### P04 blocker 1 · the interaction candidate keeps the source skeleton

Framewright refused the P03/P04 interaction candidate because RAC keyed the armature node `Rig` and the candidate's rest transforms drifted from the library GLB. The fix is in RAC only and does not loosen Framewright. It is commit `2a9e9cc` (`glb_rest_pose.py`, `animation_packet.armature_carries_root`, `--rest-source`, `animation_workflow.skeleton_source`, `interaction_candidate.kept_skeleton`).

| Check (HALL-010 contact, chain 3) | Before (P04 candidate c3) | After (`2a9e9cc`) |
| --- | --- | --- |
| Joints, names and order equal to the source | 53, equal | 53, equal |
| Parents equal | yes | yes |
| Joints whose rest values differ from the source (exact comparison) | **52** | **0** |
| Animation channels that target a non-joint | **1** (`Rig` translation, rotation, scale) | **0** |
| Channels compared with c3 | 159 in common, 3 only in c3 (`Rig`) | worst value difference 0.0, no timing or count difference |
| Skeleton check | failed | **passed** |

The source is UAL1 `AnimationLibrary_Godot_Standard.glb` (sha256 `1b7bf678…`). The candidate is `557dd5ed…`. The receipt's `skeleton_identity.equal` is true, and `animated_non_joints` is empty. Evidence: `scratchpad/g02-evidence/p04-blocker1/` (`run1/skeleton-check.json`, `run1/channels-vs-c3.json`, `c3-before-skeleton-check.json`). RAC tests: `tests/test_glb_rest_pose.py`, `tests/test_animation_interaction.py`, `tests/test_animation_workflow.py`. This run also adds `test_identity_names_a_reparented_joint`, which closes sabotage row B06.

#### The package

`framewright.motion-package/1` is a JSON manifest with its own version, opt-in. It is documented in `docs/MOTION_PACKAGE.md` with a schema in `schemas/motion-package.schema.json`. Paths are package-relative and it carries no private data. It holds:
- a rest-only rig FBX (no animation stack) and one animation-only FBX per clip;
- the skeleton with full-precision rest transforms;
- per-clip frames and fps as integers, root travel, and events whose times are exact fractions, with kinds `gameplay`, `audio`, `fx`, `contact_open` and `contact_close`;
- curves, and contacts (chain, effector offset, anchor, weight curve).

The fixture is built from licensed bytes only: UAL1 (CC0) and the HALL-010 contact candidate. Package A has `idle-loop`, `walk-loop`, `roll-rm` and `interact` r1. Package B changes only `interact` (r2: the grip and release become `contact_open` and `contact_close`, plus the `LeftHandIKAlpha` curve and the contact).

#### Round trip into Unreal after a fresh reload

The verify runs in a second `UnrealEditor-Cmd` process that loads only assets already on disk (`engine/verify/verify-after-refactor.json`, engine 5.8.4-58902052).

| Item | Package | Unreal after a fresh reload | Result |
| --- | --- | --- | --- |
| Skeleton | 53 bones, root `root` | 53 bones; 49 names renamed dots to underscores by Interchange, mapped explicitly; parents checked | exact |
| Reference pose | authored rest | worst **0.018 mm** (DEF-f_middle_03_L); tolerance 1 mm | pass |
| Roll_RM root motion | 499.143 cm along +Y | root motion enabled; 499.143 cm stored; **0.0 cm left in the pose** | pass |
| Frames | idle 75, walk 40, roll 44, interact 60 intervals | the same | pass |
| roll-rm events | takeoff 1/5, land 9/10, dust 19/20 s | float triggers 0.2000000030, 0.8999999762, 0.9499999881; the exact fraction carried in each notify | exact |
| interact events | grip 5/8, knock 7/8, release 11/8 s | the same, exact in float | exact |
| `LeftHandIKAlpha` (r2) | 61 keys | 61 keys; worst value error 2.45e-8; worst time error 5.6e-8 s | pass |

| Reimport | Plan | Result |
| --- | --- | --- |
| Package A into an empty sandbox | rig established, 4 clips new | imported |
| Package B over A | rig same; roll, walk and idle skipped as identical; interact r2 a **candidate beside r1** | imported; all 6 asset hashes from A unchanged; only `Clips/interact/r2/Interact.uasset` added |

| Refusal package | Named error | Left behind |
| --- | --- | --- |
| absolute path | `private` | nothing in memory; registry unchanged; staging removed |
| escaping path | `path.escape` | same |
| tampered hash | `file.hash` | same |
| lying FBX (75 frames against 60) | `clip.frames` | same; content unchanged |
| different rig | `reimport.rig` | same |
| renamed clip | `reimport.name` | same |
| reused revision | `reimport.revision` | same |

#### Engine tests, headless, at 30, 60 and 120 Hz

Each test ticks a `UWorld` game world through `FTestWorldWrapper` with `CharacterMovementComponent`, under `UnrealEditor-Cmd -nullrhi -unattended -nosplash -nosound`. The final reference run is `engine/tests/run13`: all 8 tests succeed, and the trace check replays 51 playbacks with 0 mismatches.

| Test | 30 Hz | 60 Hz | 120 Hz |
| --- | --- | --- | --- |
| Locomotion: capsule travel over 2 s at 150 cm/s (controller-owned) | 300.0 cm | 300.0 cm | 300.0 cm |
| Locomotion: root drift from the capsule | 0 | 0 | 0 |
| RootDriven: capsule travel, blend 0 (authored 499.143 cm) | 499.1447 | 499.1445 | 499.1444 |
| RootDriven: root bone offset from the capsule | 0 | 0 | 0 |
| RootDriven: worst hips jump per tick, blend 0 / 0.15 s | 7.86 / 7.86 cm | 8.14 / 3.93 cm | 9.00 / 1.96 cm |
| Warp inside the 60 cm bound (target 50 cm off): end from target | 0.0 cm | 0.0001 cm | 0.0002 cm |
| Warp outside (target 150 cm off): refused, end from the natural end | 0.0 cm | 0.0001 cm | 0.0002 cm |
| Contact reachable (−4, 3, −2) cm: IK error | 0.0 | 0.0 | 0.0 |
| Contact beyond reach (4, −3, 2) cm: short by / error against the reach limit | 2.035 / 0.0 cm | 2.035 / 0.0 cm | 2.035 / 0.0 cm |
| Contact: palm to anchor; prop slip | 0.0065 cm; 0 | 0.0088 cm; 0 | 0.0088 cm; 0 |
| Contact: ticks held / prop attached | 25 / 23 | 49 / 45 | 97 / 90 |
| Crossover: hand difference, walk base against reference-pose base | 0 cm | 0 cm | 0 cm |

The 0.15 s blend hips jump at 30 Hz equals blend 0 because it is set by the roll's own speed, not by the hand-over.

| Exit case (interact, prop held, IK on) | Fired before the exit | Exits | Contact released | Worst hand step from the exit / allowed share (30 · 60 · 120 Hz) |
| --- | --- | --- | --- | --- |
| cancel before the grip (0.5 s) | none | 1 | 0 | 33% · 16% · 8% / allowed 35% · 22.5% · 16.3% |
| cancel during the contact (1.0 s) | grip, knock | 1 | 1 | 27% · 14% · 7% |
| cancel on the knock's own tick (0.875 s) | grip only; the cancel wins | 1 | 1 | 27% · 14% · 7% |
| cancel after the release (1.6 s) | grip, knock, release | 1 | 0 (already closed) | 23% · 12% · 6% |
| interrupted by another montage (1.0 s, 0.1 s blend) | grip, knock | 1 | 1 | 53% · 27% · 14% / allowed 60% · 35% · 22.5% |

In every case, nothing fires after the exit, the prop is detached, and the IK weight is 0 from the tick after the exit. The allowed share is 1.5 ÷ blend ticks + 0.1, the steepest slope of the engine's eased blend plus a tenth for the clips' own motion.

| Repeat: native engine notify, ticks late against the rule | 30 Hz | 60 Hz | 120 Hz |
| --- | --- | --- | --- |
| takeoff 1/5 s | 0 | 0 | 0 |
| land 9/10 s | 0 | **1** | **1** |
| dust 19/20 s | 0 | **1** | **1** |
| grip 5/8 s, knock 7/8 s, release 11/8 s | 0 | 0 | **1** |

The performer's rule-driven dispatch fires every event exactly once, on the rule's tick, at every rate; the trace check requires that. The engine's own float-time notifies are reported, not required: they are the original "events arrived late" defect.

#### Cook

`UnrealEditor-Cmd <project> -run=cook -targetplatform=Windows -nullrhi -unattended -nosplash -nosound`, CPU only (`engine/cook/cook-2.log`). The cooked game was not launched.

| Item | Result |
| --- | --- |
| Outcome | `Success - 0 error(s), 0 warning(s)`; 585 packages cooked, 7 skipped by platform, 592 in total |
| Time | cook by the book 21.9 s in total; the whole process ran 40 s |
| `/Game/RACMotion` assets in `Metadata/ReferencedSet.txt` | all 7: the rig, its skeleton, and `idle_loop` r1, `walk_loop` r1, `roll_rm` r1, `interact` r1 and `interact` r2 |
| Built from | the final source (`build-final.log`), the same binaries as run13 |

#### Run record

| Step | What ran | Evidence | Result |
| --- | --- | --- | --- |
| P04 blocker 1 | interaction-candidate stage, Blender 5.3 `-b` CPU, HALL-010 request 3 | `p04-blocker1/run1/` | skeleton equal to the source; committed `2a9e9cc` |
| Fixture | recipe and HALL-010 candidate from UAL1, Blender CPU | `fixture/` | licensed bytes only |
| Packages | `motion_package.py build` for A and B, plus 7 refusal packages | `packages/` | built and self-verified |
| Sandbox | `motion_sandbox.py` writes `scratchpad/ue-sandbox/RACMotionSandbox` (marker, plugin copy, `DefaultGame.ini` with `DirectoriesToAlwaysCook=/Game/RACMotion`) | `tools/ue_build.sh` | built with `Build.bat`, Development Editor |
| Import A, then B | `motion_package_import.py`, in `UnrealEditor-Cmd -nullrhi` | `engine/import/` | imported; B's interact r2 a candidate beside r1 |
| Fresh-process verify | second process, assets from disk only | `engine/verify/verify-after-refactor.json` | passed |
| Refusals | 7 packages, each in its own process | `engine/refusals/`, `engine/refusals-after-refactor/` | each refused by name; nothing left behind |
| Engine tests | `Automation RunTests RAC.Motion`, `-nullrhi` | `engine/tests/run1` … `run13` | run13 (final source): 8 of 8 succeed |
| Trace check | `scripts/ue5/motion_trace_check.py` | `engine/tests/run13/trace-check.json` | 51 playbacks, 0 mismatches |
| Cook | `-run=cook -targetplatform=Windows -nullrhi` | `engine/cook/cook-2.log`, `cook-2-ReferencedSet.txt` | see the cook table |
| Sabotage | `tools/sabotage.py` | `sabotage/results.json` | see the sabotage table |

Engine runs, in order:
- **run1:** crashed, because the test world had no game instance. Fixed by moving to `FTestWorldWrapper`.
- **run2:** Contact failed: the target lay 2.035 cm beyond the arm's reach (see the findings).
- **run3:** passed, but the engine's own notifies never fired.
- **run4:** the first run with native notifies, after the `UpdateCounter` fix.
- **run5:** the earlier reference run.
- **run6 to run12:** this session's blend-out, crossover and exit-test work.
- **run13:** the final reference run, built from clean source after the sabotage rows.

All processes were `UnrealEditor-Cmd.exe` with `-nullrhi -unattended -nosplash -nosound`, or Blender `-b --factory-startup`. No editor UI, PIE, cooked game or GPU work was run.

#### Decisions made without the artist

- **The `dust` fx event at 19/20 s on Roll_RM.** It gives the roll an fx event late in the clip, at a time that is not exact in float.
- **The contact geometry from HALL-010.** The chain (upper arm, forearm, hand L), the effector offset, the anchor and the `LeftHandIKAlpha` weight curve are taken from the HALL-010 contact receipt.
- **The contact displacements.** The test moves the anchor by (−4, 3, −2) cm, which the arm can reach, and by (4, −3, 2) cm, which it cannot. The HALL-010 contact pose holds the arm fully extended, so the second target is 2.035 cm beyond reach. The test requires the hand to stop at the reach limit within 0.1 cm, not to reach the target. The IK has no stretch.
- **The warp numbers.** The bound is 60 cm. The target inside is 50 cm off the natural end and the target outside is 150 cm off.
- **Locomotion acceleration.** MaxAcceleration and braking are 1e6, so the commanded speed is exact from the first tick. Acceleration curves are not tested.
- **The cook setting.** `DirectoriesToAlwaysCook=/Game/RACMotion` in the sandbox's generated `DefaultGame.ini`, so content no map references is cooked.
- **Blend-out and crossover behaviour.** A montage that is blending out is evaluated until its weight is zero. Montages crossing over share the slot by normalised weights, as the engine's slot node does. The no-pop bound is 1.5 ÷ blend ticks + 0.1 of the settle distance.
- **The IK is released on the exit tick, with no fade.** That is what "released on every exit" requires. The hand moves by up to the contact displacement on that tick (a limit, below).

#### Findings

- **The original "events arrived late" defect.** Unreal's own float-time notifies fire up to one tick late at 60 and 120 Hz when an event falls exactly on a tick. For example, land at 9/10 s is due on tick 54 at 60 Hz, but the engine fires it on 55. The performer's integer rule fires on the exact tick at every rate.
- **A custom `FAnimInstanceProxy` with no graph never counts its updates.** The mesh then re-ticks it at zero time every frame, which clears the notify queue before dispatch, so the engine's own notifies never fire. The fix is to override `UpdateAnimationNode` to increment `UpdateCounter`, as `FAnimSingleNodeInstanceProxy` does. Slot notifies also need the slot registered and weighted.
- **Found by the sabotage sweep: a stop or interruption popped the pose.** The anim instance skipped montages that were blending out, so the whole pose jumped to the base on the exit tick. Fixed: they are evaluated until their weight is zero. A related bug was that montages crossing over were blended one after another, unnormalised. The base pose then leaked in during an interruption by up to 13.05 cm at the hand (30 Hz). Fixed with normalised weights. This also unmasked E08.
- **The HALL-010 contact pose holds the arm fully extended.** Any displacement that lengthens the reach cannot be met without stretch.

#### Tests and checks

| Check | Result |
| --- | --- |
| Focused RAC tests (`test_motion_package`, `test_motion_trace_check`, `test_glb_rest_pose`, and the three test files of `2a9e9cc`) | 195 passed, 0 failed (JUnit `focused.xml`) |
| Full RAC suite, once at the end on `8008ec0` | 1999 tests, 0 failures, 0 errors, 62 skipped, 422 s (JUnit `full-suite-final.xml`) |
| `ruff check src tests scripts` | all checks passed |
| `scripts/check_stage_syntax.py` | 467 stage files parsed, 0 failed |
| Engine `RAC.Motion` (run13) | 8 of 8 succeed |
| Trace check (run13) | 51 playbacks, 0 mismatches |

#### Sabotage sweep

`tools/sabotage.py` applies one mutation at a time to a guard. It runs the guard's checks, then restores the file and confirms it by sha256. Each row records an original-bytes backup and a pending marker until the restore is confirmed. Engine rows rebuild the sandbox plugin and run `RAC.Motion.*` plus the trace check. U01 runs the real import against a lying FBX and restores the sandbox byte-exact from a snapshot. A compile error would count as INVALID; none occurred.

**Result: 46 rows, 46 CAUGHT, 0 MISSED, 0 INVALID. Every row was restored byte-exact.**

The first pass MISSED these rows, and each was fixed with a test (`sabotage/first-pass-missed.txt`):

| Row | Why it was missed | Fix |
| --- | --- | --- |
| M03 | The file resolver's own check was only reached through the manifest check. | A test of the resolver by itself. |
| M15 | No test closed a contact that was never opened. | A dispatch case where the close fires without its open. |
| B06 | The identity's parent check was masked by the overall flag. | `test_identity_names_a_reparented_joint`. |
| E08 | The first pass checked only the performer's IK flag. On the second pass the anim instance skipped montages that were blending out: a real pop on every stop or interruption, which also hid the curve. | The Exit test requires zero IK weight after the exit. Blending-out montages are now evaluated (guarded by E09). The Exit test bounds the hand step by the blend. |
| E10 | Unnormalised crossover stayed inside the step bound. | The new `RAC.Motion.Crossover` test: 13.05 cm caught at 30 Hz. |

Resume check. The previous session ended during E01 and left E01's mutation in `RACMotionFiringRule.cpp` and in the sandbox's plugin copy. It was found by checking every row's original text against the current file, then restored. All 46 guards were confirmed in place before and after each later run, and the sandbox was rebuilt from clean source. E01 to E07 were then rerun on the final source. The `tests/test_glb_rest_pose.py` edit is the intended B06 test, committed as `6f070d5`.

| Row | Guard | File | Verdict | Restored byte-exact | What failed |
| --- | --- | --- | --- | --- | --- |
| M01 | manifest: an absolute path is refused | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-path.absolute-not package-relative0] |
| M02 | manifest: an escaping (..) path is refused | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-path.escape-".."] |
| M03 | verify: a resolved path must stay inside the package | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_the_file_resolver_refuses_a_path_outside_the_package_by_itself |
| M04 | manifest: no local or private path anywhere | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-private-looks like a local path0] |
| M05 | verify: every file matches its sha256 | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_missing_resized_or_changed_file_is_refused[<lambda>-file.hash] |
| M06 | verify: every file matches its byte count | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_missing_resized_or_changed_file_is_refused[<lambda>-file.size] |
| M07 | verify: rest component_cm chains from the local rest (1e-3 cm) | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_the_skeleton_rest_pose_and_curves_must_be_what_the_rig_identity_says |
| M08 | verify: a contact chain is one parent-to-child limb of the rig | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_contact_chain_must_be_one_limb_of_the_rig |
| M09 | manifest: a contact chain names three distinct bones | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-contact.chain-three distinct bones] |
| M10 | manifest: a contact weight curve is one of the clip curves | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-contact.curve-weight_curve] |
| M11 | manifest: an event frame agrees with its exact time | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-event.frame-time x fps] |
| M12 | rule: fire on ceil(t*Hz), so an exact tick is not late | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_an_event_fires_on_the_first_tick_at_or_after_its_exact_time[time0-30-6] |
| M13 | rule: a cancellation wins over an event on its tick | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_each_event_fires_once_and_a_cancellation_releases_the_contact_once[30] |
| M14 | rule: a cancellation after the end cancels nothing | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_each_event_fires_once_and_a_cancellation_releases_the_contact_once[30] |
| M15 | rule: a contact is released once, only if it opened | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_each_event_fires_once_and_a_cancellation_releases_the_contact_once[30] |
| M16 | reimport: contacts are part of clip content | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_reimport_skips_identical_clips_and_imports_a_changed_one_beside_the_old |
| M17 | reimport: the same revision with new content is refused | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_an_unrelated_replacement_is_refused_whole[<lambda>-reimport.revision] |
| M18 | reimport: a different rig is refused | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_an_unrelated_replacement_is_refused_whole[<lambda>-reimport.rig0] |
| M19 | reimport: a clip id keeps its name | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_an_unrelated_replacement_is_refused_whole[<lambda>-reimport.name1] |
| M20 | manifest: the licence is open data | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_a_malformed_manifest_is_refused_with_a_named_rule[change-license-not admitted] |
| M21 | engine skeleton: same parents through the name map | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_bone_names_map_to_unreal_explicitly_and_the_hierarchy_is_checked |
| M22 | engine skeleton: renamed bones may not collide | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_bone_names_map_to_unreal_explicitly_and_the_hierarchy_is_checked |
| M23 | engine rest: reference pose within 1 mm of the package rest | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_the_engine_reference_pose_must_be_the_package_rest_within_a_millimetre |
| M24 | engine events: exact time and kind kept | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_the_engine_must_store_every_event_once_with_its_exact_time_and_kind[<lambda>-exact time] |
| M25 | engine events: the engine trigger time is the exact time | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_the_engine_must_store_every_event_once_with_its_exact_time_and_kind[<lambda>-sits at] |
| M26 | engine frames: the engine counts frames - 1 intervals | `motion_package.py` | CAUGHT | yes | FAILED tests/test_motion_package.py::test_an_engine_counts_frame_intervals_and_must_agree_on_length |
| M27 | trace check: fired events must match the rule | `motion_trace_check.py` | CAUGHT | yes | FAILED tests/test_motion_trace_check.py::test_a_playback_that_departs_from_the_rule_is_reported[<lambda>-fired0] |
| M28 | trace check: the exit must match the rule | `motion_trace_check.py` | CAUGHT | yes | FAILED tests/test_motion_trace_check.py::test_a_playback_that_departs_from_the_rule_is_reported[<lambda>-exits0] |
| M29 | trace check: the release must match the rule | `motion_trace_check.py` | CAUGHT | yes | FAILED tests/test_motion_trace_check.py::test_a_playback_that_departs_from_the_rule_is_reported[<lambda>-released0] |
| B01 | P04 blocker 1: the candidate GLB keeps the source skeleton | `interaction_candidate.py` | CAUGHT | yes | FAILED tests/test_animation_interaction.py::test_the_stage_hands_over_only_a_glb_on_the_source_skeleton_keying_only_its_joints |
| B02 | P04 blocker 1: rest restore refuses more than float drift | `glb_rest_pose.py` | CAUGHT | yes | FAILED tests/test_glb_rest_pose.py::test_a_real_skeleton_change_is_refused_and_the_file_is_left_alone[<lambda>-translation of calf] |
| B03 | P04 blocker 1: identity refuses animated non-joints | `glb_rest_pose.py` | CAUGHT | yes | FAILED tests/test_glb_rest_pose.py::test_a_clip_that_keys_the_armature_node_is_not_the_source_skeleton |
| B04 | P04 blocker 1: the armature is keyed only without a root bone | `animation_packet.py` | CAUGHT | yes | FAILED tests/test_motion_trace.py::test_the_armature_object_is_keyed_only_when_it_stands_in_for_a_root_bone |
| B05 | P04 blocker 1: the skeleton source is the library GLB the recipe binds | `animation_workflow.py` | CAUGHT | yes | FAILED tests/test_animation_workflow.py::test_a_native_route_export_restores_its_rest_pose_from_the_library_glb_the_recipe_binds |
| B06 | P04 blocker 1: identity compares joint parents | `glb_rest_pose.py` | CAUGHT | yes | FAILED tests/test_glb_rest_pose.py::test_identity_names_a_reparented_joint - ... |
| U01 | Unreal consumer: imported frames are compared with the package | `motion_package_import.py` | CAUGHT | yes | the lying FBX was no longer refused as clip.frames (outcome imported, refusal None) |
| E01 | engine rule: FireTick = start + ceil(N*Hz/D) | `RACMotionFiringRule.cpp` | CAUGHT | yes | engine tests failed: Exit, FiringRule, Repeat (Expected '120 Hz, cancel-on-knock-tick: the cancellation lands on the knock's tick' to be 136, but i... |
| E02 | performer: the cancellation is applied before events on its tick | `RACMotionPerformer.cpp` | CAUGHT | yes | engine tests failed: Exit (Expected '30 Hz, cancel-on-knock-tick: nothing fires on or after the exit tick' to be true. |
| E03 | performer: every exit releases prop and contact | `RACMotionPerformer.cpp` | CAUGHT | yes | engine tests failed: Exit (Expected '30 Hz, cancel-during-contact: the contact is released once if it opened' to be 1, but it was 0. |
| E04 | performer: a warp target outside the bound is refused | `RACMotionPerformer.cpp` | CAUGHT | yes | engine tests failed: Warp (Expected '30 Hz, outside: a target beyond the bound is not warped to' to be false. |
| E05 | performer: the end tick is (frames - 1) / fps after the start | `RACMotionPerformer.cpp` | CAUGHT | yes | trace check: {"playbacks": 51, "mismatches": 51} |
| E06 | anim instance: counts its updates so engine notifies dispatch | `RACMotionAnimInstance.cpp` | CAUGHT | yes | engine tests failed: Repeat (Expected '30 Hz, roll-rm: the engine dispatches takeoff once' to be 1, but it was 0. |
| E07 | anim instance: a montage is sampled with its root motion extracted | `RACMotionAnimInstance.cpp` | CAUGHT | yes | engine tests failed: RootDriven (Expected '30 Hz, blend 0.00 s: the root bone never leaves the capsule (worst 499.1447 cm)' to be true. |
| E08 | anim instance: the hand IK is off unless the performer enables it | `RACMotionAnimInstance.cpp` | CAUGHT | yes | engine tests failed: Exit (Expected '30 Hz, cancel-before-grip: no IK weight after the exit' to be 0.000000, but it was 0.548265 and outside tolera... |
| E09 | anim instance: a montage blending out is still evaluated (no pop) | `RACMotionAnimInstance.cpp` | CAUGHT | yes | engine tests failed: Exit (Expected '30 Hz, cancel-before-grip: the clip blends out (worst step 58.27 of 53.67 cm, at most 35%)' to be true. |
| E10 | anim instance: montages crossing over share the slot (weights normalised) | `RACMotionAnimInstance.cpp` | CAUGHT | yes | engine tests failed: Crossover (Expected '30 Hz: the base pose has no say under a full slot (worst 13.0484 cm, tick 16)' to be true. |

#### Limits

- **No cooked playtest.** The cook is proven by its log and `ReferencedSet.txt`. The cooked game is never launched, because launching it would render (the GPU limit). The headless engine tests run in the editor binary, not in a cooked build.
- **No performance trace, and no human verdict.** The engine tests prove timing, travel, release and pose numbers only. Nobody has looked at the motion.
- **One engine and one rig.** Unreal 5.8.4 with Interchange, and the UAL1 53-bone rig. Other engines and rig profiles are untested.
- **Some import checks are swept only through their pure functions.** In the Unreal import script, the rest and event wiring is swept through the functions in `motion_package.py`. Only the frames wiring (U01) has its own engine-level sabotage row. The real verify and refusal runs do exercise all of them.
- **The IK release.** It happens on the exit tick with no fade, so the hand moves by up to the contact displacement on that tick. The IK is two-bone with no stretch.
- **Locomotion uses instant acceleration.** Acceleration curves, slopes, stairs and network replication are untested.
- **Not run:** the G01 trace script against this sandbox, and anything in Framewright (the Framewright half was not started; the goal file was not edited). The G01 sandbox `RACTraceSandbox` was not touched.

#### Checkpoint

RAC clone `scratchpad/rac-g02`, branch `feat/directed-performance-g02`, on `a9d4717`. Nothing was pushed.

| Commit | What |
| --- | --- |
| `2a9e9cc` | fix: keep the library skeleton exactly in exported clip GLBs (P04 blocker 1) |
| `6f070d5` | test: name a reparented joint in the skeleton identity check |
| `c48bbda` | feat: build and check a versioned motion package for game engines |
| `c693d23` | feat: import a motion package into Unreal and play it under test |
| `8008ec0` | docs: describe the motion package and its Unreal consumer |

Sandbox: `scratchpad/ue-sandbox/RACMotionSandbox`, holding packages A and B and the build from the final source. Evidence: `scratchpad/g02-evidence/`. No Unreal or Blender process of this run is left running.

**Next:**
1. Land the branch in RAC after the artist's review, then pin it in Framewright.
2. Framewright half: export a motion package from a reviewed clip, using the same rules.
3. A human verdict on the motion in a lit, interactive session on a machine with a safe GPU driver.
4. A cooked playtest with a performance trace, once rendering is allowed again.

### G02 results, Framewright side · exporting a motion package

Recorded on 18 December 2026. Evidence is in `scratchpad\g02-evidence\framewright\`; names below are relative to it. The Framewright clone is `scratchpad\g02fw` (branch `feat/directed-performance-g02`, from `f29e0bf`, tested at `8a0692b`); the RAC clone is `scratchpad\rac-g02` (`b39f63a`).

**Contract-verified:** the export service, its gate, its verification of the
compiler's package, idempotency and versioning, restart reconciliation, the
v38 migration, project scope and deletion, the download, and the manual panel
on desktop Chromium and iPad WebKit. **Verified once on the real chain (CPU):**
RAC `b39f63a` through Framewright's own `CompilerGateway`, RAC's offline
consumer, and a headless Unreal import of the downloaded packages. **Not
started:** a human verdict, an assistant tool, a cooked playtest.

#### What the artist does

In Scene, with the actor selected, the "Game-engine package" panel sits under
the Motion inspector and opens on demand (opening it describes the compiler,
which starts a process).

1. It lists approved attempts only. Before any approval it says "Approve a motion
   candidate first" and offers "Check again".
2. For the chosen attempt it shows what will be built: the skeleton profile, the
   licence, the weight curve (`LeftHandIKAlpha` from the contact's effector), and
   each covered event at its exact time in the clip (grip 5/8 s, knock 7/8 s,
   release 11/8 s on HALL-010).
3. The artist names the clip (default `Arm_raise_A1`; letters, digits and
   underscores) and gives each free event a kind: gameplay, audio or fx. The
   contact's edges are fixed as `contact_open` and `contact_close`.
4. "Export for a game engine" queues an owned export. The row moves from waiting
   to packaging to "Packaged and verified", with the manifest hash, the file list
   and its size.
5. "Download package" gives `<package_id>.zip`. The zip holds the package folder
   `<package_id>/...` exactly as recorded.

The same choices again answer "already holds these choices; nothing new was
made". A changed kind or name makes the next revision, listed above the first.

#### How it is built

| Part | What it does |
| --- | --- |
| `MotionPackageExportService` | The gate, the request, the owned job, the receipt and package checks, the download. Additive: it reads the approved attempt's stored record, receipt, candidate GLB and library asset; it does not touch `MotionCandidateService` internals. |
| `MotionPackageExportRunner` | A hosted runner with its own signal: on start it reconciles, then works the queue. |
| Table `MotionPackageExports` (v38) | One immutable row per export, unique per (project, idempotency key) and per (project, clip id, revision). Project query filter. Deleted with the project. |
| Routes | `GET`/`POST /api/motion-candidates/{attemptId}/motion-packages`, `GET /api/motion-packages/{exportId}`, `GET /api/motion-packages/{exportId}/download`. |
| `MotionPackageExportPanel.tsx` | The manual panel. |
| RAC `motion-package` stage (`b39f63a`) | Builds the Unreal-target FBX and full-precision events and curve from the candidate's own receipt. Framewright requests it through `ICompilerGateway.RunStageAsync`. |
| `scripts/e2e-compiler-stub.ps1` | The stand-in answers `motion-package` with a real-shaped folder (stand-in FBX text, the candidate GLB, a curve) for the browser journey. |

**The gate (checked when the panel reads, when an export is asked for, and again
when the job starts):** the attempt is Approved and Completed with a clip; the
library still holds that clip asset with the approved content hash and its
stored bytes still hash to it; the attempt's `candidate/receipt.json` and
`candidate/candidate.glb` still hash to the recorded values; the library is
configured; its licence evidence still hashes to the cleared value; and both
contact edges are among the covered events. A failure is a 409 in plain words
("Attempt 1's candidate file has changed or is gone, so it cannot be packaged.").

**What Framewright sends the compiler:** the candidate receipt's path and sha256,
the clip id, name and revision, each event as an exact fraction
(`(frame − clip_start_frame) / fps`, reduced), the licence id and the evidence
path and sha256, and a provenance object of ids and hashes only (export id,
inputs sha, revision, attempt id, number, decision, time, interaction request
id, receipt sha, clip sha, library id and sha, licence). No names, notes or
paths travel in provenance.

**What Framewright checks before recording a package (any failure is Failed,
"It was not recorded."):** the receipt's schema, its own request id,
`human_approved: false`, the package id, the manifest sha the receipt names,
and the clip id, name and revision; the manifest's schema, package id, licence,
skeleton profile, the one clip, exactly the events, kinds and times asked for,
the contact and its weight curve; every bound file is package-relative, inside
the folder, not a link, of the recorded size and sha256, bound once; nothing in
the folder is unbound; and no file, in UTF-8 or UTF-16, names the data root, the
user profile, the compiler checkout, the library or licence folders, the user
name, or a `\Users\` or `/Users/` path. A refusal from the compiler is kept in
its own words, with those folders replaced by `<local>`.

**Versioning:** the inputs hash covers the schemas, attempt id, clip content
hash, receipt sha, library id and sha, licence id and evidence sha, skeleton
profile, weight curve, clip id and name, and every event's name, kind and time.
An existing Completed, Queued or Running export with the same inputs is
returned (`reused: true`) and nothing runs. Otherwise the revision is one more
than the project's highest for that clip id, and the package id is
`fw-<first 12 hex of the attempt id>-r<revision>`. This matches the consumer's
rule that changed content under the same clip id needs a higher revision.
An idempotency key replays its own export; the same key with other choices is
a 409.

**Restart:** a Queued export is Interrupted ("before the compiler was started").
A Running one is adopted only when its `receipt.json` answers its own request id
and its manifest exists; it then goes through the same checks. Anything else is
Interrupted. Nothing is resubmitted.

**Download:** Completed only. Every recorded file is re-hashed first; a changed
file is a 409 ("clips/good-a1.fbx no longer matches the package as it was
recorded"). Entries are sorted and stamped with the completion time, so the zip
is the same bytes every time.

#### Real chain, CPU only

`tests/StoryboardStudio.Api.Tests/DirectedPerformanceG02RealCompilerTests.cs`,
opt-in (the P04 variables plus `FRAMEWRIGHT_G02_PYTHON`; skipped otherwise).
RAC `b39f63a` through `tools/rac-g02.cmd`, Blender 5.3 in background mode,
the CC0 UAL1 Standard library's Interact clip, HALL-010 laid out as in P04.

| Step | Result |
| --- | --- |
| Candidate (P04 chain) | Completed in 40.9 s; baseline 311.476 mm fails, candidate 0.039 mm holds |
| Before approval | not exportable: "is not approved" |
| Export r1 (`Door_Knock`, knock = audio) | Completed in 8.7 s; 14 files, 1,903,288 bytes; manifest `f898c8ab183b7a74…` |
| Same choices again | the same export, 0.02 s, no compiler run |
| Export r2 (knock = gameplay) | Completed in 7.7 s; manifest `e6e99b912ae16723…` |
| Download, twice each | identical bytes (r1 zip `c4b0a547…`, r2 zip `9a2e926c…`) |
| RAC `motion_package.py verify` on each extracted zip | `verified: true` for both (includes RAC's local-path scan) |
| RAC `plan` on an empty target | r1: rig `establish`, clip `new` |
| RAC `plan` r2 after recording r1 (`tools/consume_revisions.py`) | rig `same`, clip `candidate` ("changed since revision 1; imported beside it"); r1 replayed: `skip` |
| Private-text scan of both extracted packages | nothing names the user, `\Users\`, `AppData` or the scratchpad |
| Unreal 5.8.4 headless import of r1 (`-nullrhi`, `RACMotionSandbox`) | `imported`; rig `same` (the sandbox's UAL1 rig), clip `new` at `/Game/RACMotion/Clips/door_knock/r1/Door_Knock`; 60 frames, 2.0 s; events at 0.625, 0.875 and 1.375 s with kinds as exported |
| Unreal import of r2 | `imported` as a candidate at `.../door_knock/r2/Door_Knock`; knock is gameplay |
| Unreal verify in a fresh process | `passed: true`, covering `door-knock@r1` and `door-knock@r2` beside the phase-1 clips |

#### Decisions made without the artist

- **Download, not "open folder".** The panel offers the zip only. Opening a
  server folder would spawn a process on the workstation, would not work from a
  tablet, and there is no existing reveal feature to reuse.
- **Clip naming.** The clip name is the artist's (default `<Clip words>_A<attempt>`);
  the clip id is its lowercase slug. Revisions count per clip id within the project.
- **Event kinds.** Free events default to `gameplay`. The view starts from the
  last export's choices.
- **The licence policy stays the compiler's.** Framewright checks that the
  licence evidence is the cleared file; RAC's recipe and package stages decide
  which licence ids are admitted (CC0-1.0, CC-BY-4.0, CC-BY-SA-4.0). The
  e2e library is MIT, which the stand-in accepts, the same deviation as P04's stand-in.
- **The compiler's work folder** (`package-work`, Blender's export reports) stays
  beside the package in the data root. It is not part of the package or the zip.
- **A failed or refused export uses up its revision number.** The consumer only
  needs a higher revision for changed content, so gaps are harmless.

#### Tests and checks

| Check | Result | Evidence |
| --- | --- | --- |
| Focused backend `DirectedPerformanceG02*` at `c3a347b` | 7 passed, 1 skipped (the opt-in real-compiler fact) | `logs/focused-head.log` |
| Opt-in real-compiler fact | passed in 1 m 6 s | `logs/real-compiler-1.log`, `real-compiler/` |
| Full backend suite, once (on the final backend source before it was committed; only line endings and the e2e spec changed after) | 735 passed, 2 skipped (the P04 and G02 opt-in facts), 0 failed, 7 m 26 s | `logs/full-backend.log` |
| E2E G02 and P04 at `c3a347b`, desktop Chromium and iPad Pro 11 WebKit, port 5194; G02 again at `8a0692b` | 4 of 4; then G02 2 of 2 (also 2 of 2 before and after the panel style fix) | `logs/e2e-head.log`, `logs/e2e-final.log`, `screens-head/`; earlier `logs/e2e-g02-1.log`, `logs/e2e-g02-2.log`, `screens-2/` |
| `npm --prefix src/storyboard-studio-web run check` at `c3a347b` | pass, 227 unit tests | `logs/npm-check-head.log` |
| Release build `--warnaserror` (`-t:Rebuild`) | pass, 0 warnings, 0 errors. Offline, NU1900 (no vulnerability data) is itself an error under `--warnaserror`, so the clone was first restored from the local cache with `-p:NuGetAudit=false`; nothing was downloaded | `logs/release-build.log` |
| `scripts/public-release-audit.ps1` at `c3a347b` and at `8a0692b` | passed both times | `logs/public-release-audit.log`, `logs/public-release-audit-final.log` |
| RAC stage tests `tests/test_motion_package_stage.py` | 27 passed | (phase-2 RAC run) |
| Full RAC suite on `b39f63a` | 2026 tests, 0 failures, 0 errors, 62 skipped, 376 s; ruff clean | `rac-full-suite.xml` |
| RAC stage, real CPU Blender on the P04 blocker-1 candidate | ok in 5.3 s, 13 files, verify true | `rac-stage/` |
| RAC offline consumer on both Framewright revisions | verify true; plan new, then candidate, replay skip | `real-compiler/consume-revisions.json` |
| Unreal headless import and verify | imported r1 and r2; fresh verify passed | `unreal/` |

The backend tests cover: the happy path (no server paths in browser JSON, the
compiler request, an identical zip on a second download, no shipping manifest);
same inputs → same package and a changed input → the next revision (including
changed licence evidence); the approval and unchanged-clip gates (candidate
file, receipt, library bytes, licence evidence); invalid clip names and kinds;
four compiler-unavailable cases; thirteen ways a package can lie (unbound file,
private path in UTF-8 and UTF-16, changed bytes, wrong size, path escape, local
path in the manifest, wrong kind, wrong time, wrong revision, wrong manifest
sha, another request id, a human approval); refusal scrubbing; a package changed
after recording is never downloaded; restart and project scope; project
deletion; reconciliation (adopt, interrupted before outputs, queued, a foreign
receipt); and the v37 → v38 upgrade with its backup.

#### Sabotage sweep

`tools/sabotage.py` breaks one guard at a time, runs the tests that should catch
it, restores the file and confirms the bytes by sha256. A compile error would
count as NOT A TEST, never as caught.

| Row | Guard broken | Caught by | Verdict | Bytes restored |
| --- | --- | --- | --- | --- |
| F01 | an unapproved attempt is exported | `OnlyAnApproved` | CAUGHT | yes |
| F02 | a changed candidate file is exported | `OnlyAnApproved` | CAUGHT | yes |
| F03 | changed licence evidence is exported | `OnlyAnApproved` | CAUGHT | yes |
| F04 | a contact edge can be given another kind | `OnlyAnApproved` | CAUGHT | yes |
| F05 | a compiler reading another request schema is offered | `OnlyAnApproved` | CAUGHT | yes |
| F06 | the same inputs are packaged again | `TheSameInputs` | CAUGHT | yes |
| F07 | one key with other choices is replayed as the first export | `TheSameInputs` | CAUGHT | yes |
| F08 | every export is revision 1 | `TheSameInputs` | CAUGHT | yes |
| F09 | an unbound file in the package is accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F10 | a file naming the workstation is accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F11 | a file that differs from its hash is accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F12 | manifest events other than those asked for are accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F13 | a receipt for another request is accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F14 | a receipt claiming human approval is accepted | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F15 | a package changed after recording is downloaded | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F16 | a refusal keeps this workstation's folders | `APackageTheStudioCannotVerify` | CAUGHT | yes |
| F17 | a queued export found after a restart is run | `ARestartReconciles` | CAUGHT | yes |
| F18 | a receipt for another request is adopted after a restart | `ARestartReconciles` | CAUGHT | yes |
| F19 | the upgrade never creates the export table | `ADatabaseFromBeforeMotionPackages` | CAUGHT | yes |
| F20 | exports are visible from another project | `AnExportSurvivesARestart` | CAUGHT | yes |
| F21 | a deleted project keeps its exports | `AnExportSurvivesARestart` | CAUGHT | yes |
| W01 | the panel asks the compiler before it is opened | G02 desktop journey | CAUGHT | yes |
| W02 | an unapproved attempt is offered | G02 desktop journey | CAUGHT | yes |
| W03 | the chosen kind is not sent | G02 desktop journey | CAUGHT | yes |
| W04 | a clip name an engine cannot hold can be exported | G02 desktop journey | CAUGHT | yes |
| W05 | a finished export is not shown until a reload | G02 desktop journey | CAUGHT | yes |

Server: 21 of 21 caught; the G02 class passed 7 of 7 after the sweep. Browser: 5 of 5 caught; the desktop journey passed after the sweep (`sabotage-server.json`, `sabotage-e2e.json`, `logs/sabotage-output/`). W01 was first caught at a later step than intended: while approved attempts were still being read there was no status line, so the panel, open from the start, was caught only when pressing its summary closed it. `8a0692b` makes the journey read the panel's open state before it is opened; rerun, W01 is caught at that step ("Expected: false, Received: true") and the bytes were restored (`sabotage-e2e-rerun.json`, `logs/sabotage-e2e-rerun-2.log`).

RAC stage (`tools/sabotage_rac_stage.py`): S01–S10 all CAUGHT and restored
byte-exact; the RAC suite was green after the sweep (`sabotage-rac-results.json`).

#### Limits

- **No human verdict and no cooked playtest.** Nobody has looked at the exported
  motion. The Unreal check is a headless import and verify, not playback.
- **No assistant tool.** The export is a manual panel plus HTTP routes. No MCP or
  WebMCP tool proposes or starts an export.
- **One clip per package.** A package holds the one approved attempt's clip. Bundling
  several approved clips into one package is not offered.
- **One engine and one rig on the real chain.** Unreal 5.8.4 and the UAL1 53-bone rig.
- **The Unreal sandbox now also holds `door-knock` r1 and r2** beside the phase-1
  clips (registry before and after in `unreal/`). It is the G02 scratch sandbox;
  `RACTraceSandbox` was not touched.
- **The stand-in compiler does not enforce the licence policy**, and its FBX files
  are labelled text. The real chain is the proof of the FBX.

#### Checkpoint

Framewright clone `scratchpad/g02fw`, branch `feat/directed-performance-g02`, from
`f29e0bf`. RAC clone `scratchpad/rac-g02`, `b39f63a` on top of `8008ec0`. Nothing
was pushed.

| Repository | Commit | What |
| --- | --- | --- |
| RAC `rac-g02` | `b39f63a` | feat: add a motion-package run-stage for studio exports |
| Framewright `g02fw` | `43350e3` | feat: export an approved motion candidate as a versioned motion package |
| Framewright `g02fw` | `bc6a94e` | feat: export a game-engine package from the Scene inspector |
| Framewright `g02fw` | `c3a347b` | test: check a real compiler's motion package with its own consumer |
| Framewright `g02fw` | `8a0692b` | test: check the package panel is closed until the artist opens it |

`src/storyboard-studio-web/package.json` shows as modified in the clone; it is the
known CRLF phantom (`git diff --ignore-cr-at-eol` is empty) and was not staged.

**Next:**
1. Land RAC `b39f63a` with the rest of `feat/directed-performance-g02`, then pin it
   in Framewright so the `motion-package` stage is available outside the clone.
2. A human verdict on the exported motion in a lit, interactive Unreal session,
   once rendering is allowed again; then a cooked playtest with a trace.
3. If wanted: an assistant tool that proposes an export (clip name and kinds) for
   the artist to apply, sharing this service's gate.

#### After the merge · the assembled performance as a game package

Recorded on 18 December 2026, on the integration branch after both this half
and the continuous performance were merged. RAC's two branches were merged too,
as `feat/directed-performance` (`c556544`, in `scratchpad\rac-int`), so one
compiler offers `animation-recipe`, `animation-sequence`,
`interaction-candidate` and `motion-package`. The full RAC suite passes on it:
1817 passed, 62 skipped, 0 failed (`scratchpad\integration-evidence\rac-int\rac-suite.log`).
Its browser contract numbers the two new sections 17 (motion package) and 18
(planned performance).

The opt-in G02 fact was run against that compiler (Blender 5.3 on the CPU,
CC0 UAL1, HALL-010 planned as Idle 0–30 then Reach 27–75):

| Step | Result |
| --- | --- |
| First run | Failed on one assertion, as it should: the candidate was now assembled from the whole plan, so the package's events sat at 7/4, 2 and 5/2 s (frames 42, 48 and 60 at 24 fps), not the single-span 5/8, 7/8 and 11/8 s the fact pinned |
| The fact | Now asserts exact times for each mode: assembled when the compiler offers `animation-sequence`, the contact span otherwise |
| Candidate | Assembled ("Directed performance", from frame 0) in 64.1 s; holds at 0.0676 mm drift and 0.0851 mm penetration |
| Export r1, again, r2 | 12.2 s; the same export in 0.03 s with nothing run; 12.1 s. 14 files each |
| Download, twice each | identical bytes |
| RAC `motion_package.py verify` on both extracted zips | `verified: true` (`fw-7854f33e4003-r1` and `-r2`) |

The opt-in P04 fact passes against the same compiler too, in 2 m 23 s:
attempts 1 and 3 completed, attempt 2 was refused as out of reach in the
compiler's own words, and Use in performance answered 200 with the beats on
their own frames (`p04-real.log`, `p04-real\`).

Evidence: `scratchpad\integration-evidence\rac-int\g02-real-1.log` (the
expected failure), `g02-real-2.log` and `g02-real\` (the zips, requests,
receipts and `real-compiler-result.json`). Not run on the assembled package: a
headless Unreal import. The format and consumer are the ones the single-span
packages passed, but this clip has not been imported.

### Integration branch checks · 18 December 2026

The integration branch `feat/directed-performance` was checked at `0aab636`,
with P04's continuous performance and G02's Framewright half merged. Clone
`scratchpad\p00`, Windows 11, .NET 10.0.203 offline, Node 22.15.0,
Playwright 1.64.1, port 5180. Logs are in `scratchpad\integration-evidence\`.

| Check | Result | Log |
| --- | --- | --- |
| Full backend suite | 764 passed, 2 skipped (the opt-in P04 and G02 real-compiler facts), 0 failed, 10 m 5 s | `backend-full-final-2.log` |
| Earlier full backend run, at `6440d24` | 763 passed, 1 failed: `WebMcpApiTests.GenerationStatusReadsOnlyTheDurableLedger` saw `Failed` where it wrote `Queued`. The test writes a queued job with no packet straight into the ledger, and under load (16 s, not 5 s) the background job runner claimed and failed it first. It passed 5 of 5 alone and in the next full run; no change here touches it | `backend-full-final.log`, `webmcp-ledger-rerun-1..5.log` |
| `npm run check` | pass, 227 of 227 unit tests | `npm-check-final.log` |
| Release build `-t:Rebuild --warnaserror` | 0 warnings, 0 errors | `release-build-final.log` |
| Public release audit | passed | `audit-final.log` |
| Full browser journeys, desktop Chromium and iPad WebKit | Run 1 (`6440d24`): 299 passed, 10 skipped, 5 failed. Run 2 (`0aab636`): 301 passed, 10 skipped, 3 failed. Both runs took 44 minutes, against 20.6 for the same suite on `da43f61`, so the workstation was loaded | `e2e-full-final.log`, `e2e-full-final-2.log` |
| G02 journey, desktop and tablet | Failed in run 1, a real merge interaction: the stand-in now assembles the plan, so the clip is "Directed performance" and the beats sit at 7/4, 2 and 5/2 s. Fixed in `0aab636`: the journey reads the attempt's mode, pins it to the stand-in's offer and asserts exact values for both. Then 2 of 2, and 2 of 2 with `FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1` | `e2e-g02-fixed.log`, `e2e-g02-fixed-nosequence.log` |
| The other failures, rerun alone at `0aab636` | Run 1's three (blockout-motion Max promote, sketch lab, music player on the tablet): 6 of 6 on both devices. Run 2's three (two Paint in sections journeys and the person stand-in, all on the tablet): 3 of 3. Each passed in the other full run as well. They were test timeouts and WebKit "access control checks" errors from requests cancelled mid-flight, in journeys this work does not touch | `e2e-rerun-three.log`, `e2e-rerun-three-2.log` |
| RAC combined branch `c556544`, full suite | 1817 passed, 62 skipped, 0 failed | `rac-int\rac-suite.log` |
| Opt-in real-compiler facts against `c556544` | P04: passed in 2 m 23 s, Use answered 200. G02: passed in 1 m 44 s on an assembled candidate (after the expected first failure recorded in G02's section) | `rac-int\p04-real.log`, `rac-int\g02-real-2.log` |

Not achieved: a single full browser run with no failure at `0aab636`. Every
journey passed at that revision, either in the second full run or rerun on its
own.

Superseded by the next section: the failures above were traced to their causes
and fixed rather than rerun.

### G02 cooked playtest · the assembled package at fixed rates

RAC `feat/directed-performance` `3c2304f`…`5d3b485` (pushed). The assembled
HALL-010 package from Framewright's real chain (`fw-7854f33e4003`, beats at 7/4,
2 and 5/2 s) was imported into a fresh, marked Unreal 5.8.4 sandbox with the stock
consumer, headless: revision 1 imported as new, revision 2 as a candidate beside
it, and a fresh-process verify passed (53 bones, reference pose within 0.018 mm of
1 mm allowed, 75 frames, events at 1.75, 2.0 and 2.5 s, curve error 4e-9).

A new `RACMotionPlaytest` module reuses the performer, character and firing rule
and runs eight scenarios: the performance, a move, a warp request, three cancels,
a cancel on the knock's own tick, and an interrupt. A cooked Development Win64
build, rendering on, runs each rate with `bUseFixedFrameRate`, so every frame
advances game time by exactly 1/Hz and real time is held to it.

| Rate | Achieved | Late frames | Frame p50 / p95 / max (ms) | GPU p50 / p95 / max (ms) | Firing rule |
| --- | --- | --- | --- | --- | --- |
| 30 Hz | 30.000 | 0 of 706 | 33.333 / 33.446 / 33.992 | 3.97 / 9.66 / 13.35 | 8 of 8 |
| 60 Hz | 59.994 | 0 of 1383 | 16.663 / 16.840 / 19.115 | 1.53 / 4.11 / 5.56 | 8 of 8 |
| 120 Hz | 119.997 | 0 of 2733 | 8.331 / 8.434 / 8.677 | 1.77 / 3.35 / 4.79 | 8 of 8 |

Every run exited 0, released the contact on exit, kept the feet in place and
travelled the expected distance on the move; the warp was refused because an
in-place clip has no root travel. Windows 11 throttles a background game's timer,
which held the first 30 and 60 Hz runs to 25 and 53 Hz; the playtest opts its own
process out and the receipt says so. A cooked build reads event names back with a
capital letter, so cooked traces match names case-insensitively and a package
whose names differ only by case is refused. The cook refuses a sandbox whose plugin
copy differs from the checkout (the first measured runs used a stale copy and were
discarded). The RAC suite passed, 1857 with 62 skipped.

Unreal Insights traces of the same build (`-trace`) also held every rate with
every event on its tick, but the cooked game then exits 777003 from its crash
reporter after closing its log, so the measured runs leave tracing off and the
traces are kept beside them. No crash or bugcheck occurred: boot time and the
error-reporting log were checked before and after every Unreal launch, and the
runner waited whenever other GPU or Unreal work was running. Driver 621.47.

The verdict on how the motion looks is the artist's and is not recorded. The
cooked playtest, its receipt and a launcher are in the artist's Documents, in
`Codex\2026-12-18-g02-motion-playtest\` (double-click "Play G02 motion
playtest"). Evidence: `scratchpad\g02-playtest-evidence\`.

### Deterministic tests and the final gate · 18 December 2026

The artist's rule: a test that passes or fails at random is not a test. Every
failure seen on the integration branch that day was traced to a cause and fixed
at that cause; none was retried, given a longer timeout or filtered wholesale.
Each fix was proven with a reproduction that fails before it (a delay, a slowed
stand-in, a held request or a deliberately broken guard) and passes after it.

| Failure | Cause | Fix | Proof |
| --- | --- | --- | --- |
| Job-status read saw `Failed` | The test planted a queued job with no packet while the generation worker ran; the worker rescans every 5 s | The test runs without the worker (it is about the read) | A 6 s delay before the read failed it every time; passes with the worker off |
| Project interview cancelled after 13 s | A 10 s wall-clock bound on a request that only reaches a missing executable | A new check pins, without a clock, that the test host's Codex can never start; the interview already asserts the not-live fallback | Pointing the resolution at a real program fails the new check |
| ComfyUI polling tests (2) | They stopped after 1.1 s, so a slow machine failed one and let the other pass with its guard broken | Both stop after a set number of polls | With a 700 ms slowdown the old versions fail and pass wrongly; the new ones hold and catch the broken lost-prompt check |
| Paint in sections on the tablet | Opening a model asked the compiler for its capabilities four times at once, two process starts each | Questions asked together share one answer; nothing is cached after it arrives | A held stand-in proves four questions start the compiler once and a caller giving up stops only itself; making each start its own run fails it |
| Max promote: "Response has been disposed" | A route stand-in was still reading a response as the page closed | Routes are released with `unrouteAll({ behavior: 'wait' })` | Reproducer 3 of 3 before, 3 of 3 after |
| Sketch lab text field | A click could land before the saved sketch loaded, and an older draft-route answer could overwrite a newer one (app) | The canvas reports `aria-busy` until loaded; only the latest answer is applied | 4 of 4 failed before, 6 of 6 passed after with the load held back 2 s |
| WebKit "access control checks" | A request begun by a page being left is refused by WebKit | Journeys open the studio once after their setup; one helper recognises only that refusal, to this server's API, between a navigation and the next page load | Held-request harnesses fail before and pass after; the filter still reports other errors |
| Asset library journey | Fixed names made it pass only on a fresh server | Names and image bytes carry a run tag; the dialog must close after saving | Second run on one server failed before; 20 of 20 after |
| iPad library tabs moved while loading | `.asset-workspace` rows stretched the header (app CSS) | `grid-template-rows: auto 1fr` | Harness 2 of 2 failed before, 6 of 6 after |

Not caused by the code: a WebKit "WebGL: context lost" at 14:56, which is when
the NVIDIA driver was installed (Playwright's WebKit draws WebGL on that GPU).

Final gate on `3d93acf` (clone `scratchpad\p00`, NVIDIA driver 621.47, other
versions as above, port 5180). Logs are in `scratchpad\integration-evidence\final-3d93acf\`.

| Check | Result | Log |
| --- | --- | --- |
| Full backend suite | 771 passed, 2 skipped (the opt-in real-compiler facts), 0 failed | `backend-full.log` |
| `npm run check` | pass, 227 of 227 | `npm-check.log` |
| Release build `-t:Rebuild --warnaserror` | 0 warnings, 0 errors | `release-build.log` |
| Public release audit | passed | `audit.log` |
| Full browser journeys, both devices | 303 passed, 10 skipped, 1 failed: a models journey on the desktop reported `net::ERR_NETWORK_CHANGED`. Windows logged the Wi-Fi adapter roaming between two access-point radios 16 s earlier, and Chromium drops in-flight requests, even to the local server, when that happens. The journey then passed 10 of 10 on both devices with no roam during the run | `e2e-full.log`, `models-622-repeat5.log` |

Known environmental limit: this workstation's Wi-Fi adapter roamed 56 times in
the 24 hours before the gate, so a long browser run on Wi-Fi can still meet one.
A wired connection, or keeping the adapter on one band, removes it. The journeys
do not hide that error, because it can stand for a request the journey needed.

### Merged to main · 19 December 2026

`feat/directed-performance` (`bc29d77`) merged into `main` (`802883f`) as
`ef46db3`, with no conflicts. Four commits follow it on the merge branch:

- `2f9ff77`: `npm audit fix`, lockfile only. vite 8.4.4 for GHSA-p4f5-76q4-ffq7,
  a critical advisory published after `main` last passed. It failed `main`'s own
  audit.
- `da26a46`: a long scene name no longer pushes the iPad stage off screen
  (cherry-picked from `dba1bde`).
- `85b5c6d`: the library's toolbar stays put when the media pool finishes opening.
- `adc5e0b`: the scene-still journey releases its held picture by removing the
  route, not by answering it.

The first gate on the merge (`2f9ff77`) failed two iPad journeys. Neither was
retried; each was traced to its cause:

| Failure | Cause | Fix | Proof |
| --- | --- | --- | --- |
| Zip bundle: "selection-ship" not found | Select, search and sort are live while the library loads. The prompts that depend on what it holds ("N models have no thumbnail yet") sat above the toolbar and arrived with the list, so the toolbar dropped 56 px under the finger. The tap on Select landed on the search field | The prompts sit below the toolbar (app) | A new journey holds the list, notes where Select is, lets the list through and checks Select has not moved: fails on both devices before (y 191.6 to 247.6 desktop, 366.6 to 422.6 iPad), passes after; the whole spec 6 of 6 |
| Image card still: "The rendered still is empty" | The journey held the picture with `page.route` and answered it later. While a route is set, Playwright's WebKit passes every request through its interception, and there the still's multipart picture sometimes arrived empty: the page encoded 14,506 bytes, the server received only the 1,005 bytes of form fields | The journey removes the route before letting the picture through. Removing the last route continues the held request, then turns interception off (Playwright 1.65.2), and the still needs that picture loaded first | Instrumented: `toBlob` 14,506 bytes and no lost context in every run, and 1 of 4 failed with the file part missing. After the fix: 24 of 24 seeded runs on both devices, and the full gate below |

The scene-name change was first suspected for the second failure. It was ruled
out by testing: with a long-name seed, the old CSS passed and the new CSS failed
while the canvas never resized.

Final gate on `adc5e0b` (clone `scratchpad\fw-merge`, Windows 11, .NET SDK
10.0.203, Node 22.15.0, Playwright 1.65.2, port 5180). Log:
`scratchpad\fw-merge-verify2.log`. The ledger commit after it changes only this
file.

| Check | Result |
| --- | --- |
| `npm audit` (root and web) | 0 vulnerabilities |
| `npm run check` | pass, 227 of 227 |
| Release build | 0 warnings, 0 errors |
| Public release audit | passed |
| Full backend suite | 771 passed, 2 skipped (the opt-in real-compiler facts), 0 failed |
| Script checks | restore snapshot, launcher fallback, Docker environment, voice PID ownership: passed |
| Full browser journeys, both devices | 308 passed, 10 skipped, 0 failed (19.3 min) |

CI on the pull request (run 50542465164, Ubuntu) then failed two iPad journeys
that had passed locally. Neither was retried:

| Failure | Cause | Fix | Proof |
| --- | --- | --- | --- |
| P02 and P05: "Fetch API cannot load …/api/scenes (…/api/assets, …/api/webmcp/proposals) due to access control checks" | A save or staged proposal makes the server announce a change, and the library refreshes itself shortly after. A reload landing as that refresh starts makes WebKit refuse the outgoing page's reads and report each as a page error; Chromium says nothing. `16a5efa` found the same in the music player journey, and these two specs kept their own console checks without its helper | `093ac74`: both pass page errors through `refusedByNavigation()`, which accepts only that refusal of this server's `/api/` between a main-frame navigation's request and its document loading | With the page's document answered 1.5 s late (a local route on the document only), both failed 6 of 6 on the iPad project before and passed 6 of 6 after; without the delay, 12 of 12 on both devices. G02 and P04 also navigate twice but passed 6 of 6 under the same delay, so they are unchanged |

Not covered: nobody has watched an assembled clip, and the artist's human review
of the motion is still open. The opt-in real-compiler facts are rerun against
RAC `main` when the compiler pin is updated.

### RAC pinned · 19 December 2026

Framewright's documented RAC revision for the motion stages is RAC `main` at
`26a6025`, RAC main after its PR #62; the motion stages came in with RAC's
Directed Performance merge (PR #60). Both opt-in real-compiler facts ran against
a clean checkout of it, from Framewright `main` (`dca5fdd`), Windows 11, Blender
5.3, Python 3.12, CC0 UAL1 Standard:

| Fact | Result |
| --- | --- |
| `DirectedPerformanceP04RealCompilerTests` (HALL-010 assembled, handle held, every beat on its frame) | passed, 3 min 31 s |
| `DirectedPerformanceG02RealCompilerTests` (an approved candidate packaged and accepted by RAC's own consumer) | passed, 2 min 5 s |

Only the documents change: `IMPLEMENTATION_HANDOFF.md` and
`REFERENCE_ASSET_COMPILER.md` name that revision in place of the feature
branches. No human verdict on the motion is implied.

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
