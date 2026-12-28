# Goal: Rig & Animate

**Project:** Framewright
**Created:** 2026-12-28
**Branch:** `feat/rig-and-animate`, from `main` at `64213d0`.
**Overall status:** IN_PROGRESS.
**Active milestone:** none in engineering. A01-A03 wait on the artist's look. A04-A06 are proposals and need the artist's go-ahead.

Status words and evidence labels follow
[the Director Mode goal](director-mode-3d-scenes.md#status-and-evidence-vocabulary):
**D** deterministic, **A** actual application with real persistence, **H**
actual agent host, **L** live provider, **V** recorded human acceptance, **P**
packaged runtime.

## 1. Outcome

An artist opens **Animate** in the rail, picks a character already in the
library, gives it a skeleton if it has none, sees at once whether the rig bends
well, and makes it move. An assistant does the same work through MCP and can
see and measure what it made, without opening a game engine. Everything either
of them saves is the same kind of thing: an ordinary clip in the library.

In the artist's words (2026-12-28): "id click the button on the sidebar, and
click a character thats been created already. youd rig it using the tools we
have, then we can throw in some stock animations on humanoids to help make sure
the rigging is correct. Then we can also make animations, etc." and "make sure
to add the mcp hooks that help you work".

## 2. Contract

- **One engine.** `Services/Characters/` works out every pose. The page, the
  HTTP API and MCP ask it; the page never solves a pose of its own. What is
  seen, measured, saved and played in a scene is the same thing.
- **Said in terms of the body.** Directions are `[out, up, forward]`, turns are
  `[lean forward, turn left, lean left]` in degrees, hips move in leg lengths
  and hands reach in arm lengths. No bone names or axes, so one script suits a
  goblin and a giant. Feet stay where they stand unless told otherwise.
- **A saved motion is an ordinary clip.** It is a GLB on the character's exact
  skeleton (same `rac-skeleton-v1` fingerprint) with its key poses in
  `asset.extras.framewrightMotion`, so it opens again as poses. There is no new
  table. It starts unreviewed, and a new version never replaces the old bytes.
- **Rigging stays in the compiler.** The page starts the existing rig job and
  shows its result as a candidate a person accepts or refuses. Nothing here
  makes or changes geometry, weights or a skeleton.
- **What an assistant may not do.** No MCP tool starts a rig, approves,
  replaces an existing motion, or touches a scene. Seven tools only read;
  `save_character_motion` adds one unreviewed clip.
- **Works without an assistant.** Every result is reachable by hand.

## 3. Milestones

| | Milestone | Status |
| --- | --- | --- |
| A01 | Engine: recognise a humanoid, pose, picture, measure, save | `CONTRACT_VERIFIED` |
| A02 | MCP tools: list, get, pose, look, measure, check the rig, save | `CONTRACT_VERIFIED` |
| A03 | The page: pick, rig, test, watch, make and save a motion | `CONTRACT_VERIFIED` |
| A04 | Captured stock clips (idle, walk, run) on any rig | `NOT_STARTED` |
| A05 | A pose taken from a picture | `NOT_STARTED` |
| A06 | The same dragging for the scene's person stand-in | `NOT_STARTED` |

**A04** is retargeting, which belongs to the compiler. No compiler stage today
moves a library clip onto a given character, so this is a change to the
`reference-asset-compiler` repository first, and needs the artist's word. Until
then the stock motions are Framewright's own (range of motion, walk, breathe,
wave), made from key poses, so they suit any humanoid but are not captured
performances. When such clips exist they need nothing here: every library clip
on the same skeleton is already listed.

## 4. Acceptance

1. Pick a character from the rail; its address survives a refresh, and Back returns.
2. A character without a skeleton is rigged from the page, and the result is not in use until accepted.
3. Test poses and stock motions play on the character, and faults are listed with where and when.
4. A hand, a foot and the hips can be dragged by pointer, touch and keyboard; undo and redo step through whole changes; unsaved work survives a reload.
5. A saved motion survives a restart, opens again as key poses, and plays in a scene with every joint where it was made.
6. A clip for another skeleton is neither offered nor played.
7. An assistant can do 3 and 5 through MCP, see pictures, and is refused in words when it asks for something impossible.

## 5. Evidence

LEDGER

## 6. For the artist to judge

1. **Animate**, then a rigged character. Try each **Test pose**, then **Walk on the spot**.
2. **Make a motion**: move the time to the middle, drag a hand, press **Play**, name it, save it.
3. In **Scene**, place that character and choose the motion as its **Clip source**.
4. A character with no skeleton: **Rig this character**, look through the poses, then **Use this rig** or refuse it.

## 7. Origin

The artist asked on 2026-12-28 what
[neko-animator](https://github.com/neko-legends/neko-animator) (MIT, Copyright
(c) 2026 Neko Legends) had to offer. Dragging a limb by its end and measuring a
motion's faults come from there as ideas; the foot, floor, jump and loop limits
follow its motion inspector's. No code was copied. Its retargeter was left
alone, because retargeting is the compiler's.
