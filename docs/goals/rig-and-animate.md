# Goal: Rig & Animate

**Project:** Framewright
**Created:** 2026-12-28
**Branch:** A01-A03 `feat/rig-and-animate`, merged as `1e76f5c`; A07 and A08 `feat/rig-repair`, from there; A09 `feat/walk-and-jog`, from `9d7c360`.
**Overall status:** IN_PROGRESS.
**Active milestone:** none in engineering. A01-A03 and A07-A09 wait on the artist's look. A04-A06 are proposals and need the artist's go-ahead.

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
  replaces an existing motion, closes a note, or touches a scene. Nine tools
  only read; `save_character_motion` adds one unreviewed clip, and
  `suggest_character_joints` adds one note.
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
| A07 | Put a rig right: drag joints, or find them all again | `CONTRACT_VERIFIED` |
| A08 | "Something's wrong": notes that keep the moment, read and answered by an assistant | `CONTRACT_VERIFIED` |
| A09 | Stock walk, jog, start, stop and changes of pace that cross the ground | `CONTRACT_VERIFIED` |

**A04** is retargeting, which belongs to the compiler. No compiler stage today
moves a library clip onto a given character, so this is a change to the
`reference-asset-compiler` repository first, and needs the artist's word. Until
then the stock motions are Framewright's own, worked out from key poses, so they suit any humanoid but are not captured
performances. When such clips exist they need nothing here: every library clip
on the same skeleton is already listed.

**A07 and A08** came from the artist on 2026-12-28, about a courier whose legs
bent "like he has a second knee": "i am seeing the need for a feedback button"
and "knee joint sucks, let me drag it up to fix just that. minor fixes to be
sure, but things that the ai might have difficulty doing". The page says where a
joint belongs; the compiler still builds the skeleton and binds the skin. The
placed-joints request is a new input to its rig stage, so A07 by hand needs a
compiler that has it. Finding every joint again does not.

**A09** came from the artist's "Build the motions" on 2026-12-28, after a review
of four motion projects. Each motion really travels and ends in the pose the
next begins in. Whether a character crosses the ground in a scene stays the
artist's choice, through **Root motion**. The motion it replaces for films,
**Walk on the spot**, stays as a rig test.

## 4. Acceptance

1. Pick a character from the rail; its address survives a refresh, and Back returns.
2. A character without a skeleton is rigged from the page, and the result is not in use until accepted.
3. Test poses and stock motions play on the character, and faults are listed with where and when.
4. A hand, a foot and the hips can be dragged by pointer, touch and keyboard; undo and redo step through whole changes; unsaved work survives a reload.
5. A saved motion survives a restart, opens again as key poses, and plays in a scene with every joint where it was made.
6. A clip for another skeleton is neither offered nor played.
7. A joint can be dragged to where it belongs by pointer and keyboard, its twin with it; the placements survive a reload; the new rig waits beside the old one, and only the placed joints moved.
8. A note opens the same version, motion, moment and view it was written from; a suggestion can be tried, changed or closed without anything being rigged.
9. A planted foot does not move, a jog leaves the ground, and the stock motions join end to end. The view follows a character that walks away, a copy keeps its travel, and a scene holds it on its mark or carries it, exactly once, on any order of topmost bones.
10. An assistant can do 3 and 5 through MCP, see pictures, and is refused in words when it asks for something impossible.

## 5. Evidence

All on `64c5448` (2026-12-28, Windows 11), except where a line says otherwise.

| Check | Kind | Result |
| --- | --- | --- |
| Whole backend suite, three groups at once | D | 857 tests: 852 passed, 5 skipped |
| Types, lint, format and 253 page unit tests | D | Pass |
| Whole browser suite, desktop Chromium and iPad-sized WebKit | A | 356 tests: 340 passed, 10 skipped, 6 failed while the machine was at 95-98% processor load from six copies and other work. All 6 passed when rerun two copies at a time |
| Rig & Animate journeys on both devices | A | 8 of 8 |
| Saved motion in a scene, root motion Offset | A | Every joint within 1 mm |
| Release-content audit | D | Pass |
| Eleven deliberate faults | D | All caught, then restored |
| Two private rigs, 88 joints each | A | Picked, bent, walked, dragged and saved on an earlier build of this branch; opened again on this one |
| "Lift a sack", authored through the MCP tools alone by a script client | A | Saved, listed on the page and open as eight key poses. The numbers were clean while a picture showed the hands behind the shins, so an assistant is told to look as well as measure |

An independent review found twelve faults, all fixed in `64c5448` with tests
wherever a test could hold them. One of the six browser failures reported a
wrong place and not a timeout: `directed-performance-p01`, a character 300 mm
off in one capture. It passed 4 of 4 reruns, and this branch does not touch
that code; it may be an older race that only heavy load shows.

**A07 and A08**, on `4e50e92` with the compiler at `4b2a6ee`
(`feat/hand-placed-joints`), 2026-12-28:

| Check | Kind | Result |
| --- | --- | --- |
| A private character rigged with the old setup, its hips 22 cm down the thigh: one hip and one knee dragged on the page, its twin following, and a rig made by the real compiler | A | On the builds just before the review: 13.2 cm and 8.6 cm moved; the legs bend at the knee and the hip warning is gone |
| That rig corrected a second time, one knee by 20 mm | A | That knee moved 20.0 mm and the other 18 joints 0.00 mm |
| Every joint found again on the same character | A | Hips and knees where a body has them, through the route an older compiler has too |
| The hip warning over 25 rigs in one library | A | Only rigs from the old setup are named; no false alarm |
| Whole backend suite | D | 879 tests: 874 passed, 5 skipped |
| Whole browser suite, desktop Chromium and iPad-sized WebKit, three copies at once | A | 360 tests: 350 passed, 10 skipped |
| Types, lint, format and 259 page unit tests; release-content audit | D | Pass |
| Fourteen deliberate faults | D | All caught, then restored |
| The compiler's own check: tests, lint, stage syntax, wheel | D | 2,436 passed, 97 skipped; the rest pass |

An independent review of A07 and A08 found eleven faults, among them a note
that kept the wrong moment when it was written during playback, and a
suggestion that replaced the artist's own joints. All are fixed, with tests
for the ones a test can hold.

**Moved, but no rig made yet.** The artist moved a knee, closed the panel and
played the walk, which looked the same because no rig had been made and the
page did not say so. It now says so until a rig is made from those joints, and
again if that rig fails. The two joint journeys hold it on both devices, and
four deliberate faults were caught; the whole browser suite passes with it (362 tests: 352 passed, 10 skipped), as do
types, lint, format and 260 page unit tests.

**A finished rig in sight.** The artist made a rig from placed joints and the
page "seems to do nothing": it had said the new version was ready at the top of
a panel scrolled out of view. That message now stays at the top of the panel
until the version is opened or judged, and the button that made the rig opens
it. The two joint journeys hold it on both devices, and three deliberate faults
were caught.

**A09**, on `6fb5649` (`feat/walk-and-jog`), 2026-12-28, except where a line says otherwise:

| Check | Kind | Result |
| --- | --- | --- |
| Whole backend suite, three groups at once, on `f40c495` | D | 910 tests: 905 passed, 5 skipped. One line of `CharacterChecks` was tidied after it, and the 103 character tests were run again |
| Whole browser suite, desktop Chromium and iPad-sized WebKit, three copies at once | A | 366 tests: 356 passed, 10 skipped |
| Types, lint, format and the page unit tests; release-content audit | D | Pass |
| The six motions measured on the test figure and two private characters, an adult and a boy | D | Nothing slides, sinks, jumps or bends the wrong way; pictures of them looked at by the assistant only |
| A copied walk saved, then played in a scene held on its mark and moving, on two orders of topmost bones | A | Drawn and reported within 5 mm where the scene can be saved; travel applied once |
| Twenty-four deliberate faults | D | All caught, then restored |

An independent review of A09 found five faults, all fixed with tests: the hips
slider pulled a walking character back to where it began, **Loops** could do
the same to a copy with one foot out of place, the hips ran from the finger
when a drag paused, the loop check forgave a small drift and blamed every part
for one stray foot, and a binding made without a motion version lost the
shared travel.

Both together, on `d2e7d75`: 910 backend tests, 905 passed and 5 skipped; 366
browser tests, 356 passed and 10 skipped. Measured again over all 15 rigged versions of five private
characters: 68 of 90 checks are clean and none is a problem. The rest are one
foot moving 1.0 to 1.7 cm as it lands or leaves, 20 of the 22 on four old
versions of two characters.

**Known limits of A09.** On one armoured character the toes slide about 7 cm
at push-off and dip up to 2 cm below the floor, when last measured on an
earlier build; the test walk dips there too. The motions are worked out, not
captured, and have no turns, stairs or run.

**Not run:** a real agent host connected over MCP (**H**), a first
skeleton made by the live compiler from this page (the journeys use its
stand-in; A07's new rigs were made by the real one), a finger or stylus, `scripts/verify.ps1` as one command, and the packaged
runtime (**P**). Artist acceptance (**V**) is owed.

## 6. For the artist to judge

1. **Animate**, then a rigged character. Try each **Test pose**, then **Walk on the spot**.
2. **Make a motion**: move the time to the middle, drag a hand, press **Play**, name it, save it.
3. **Fix joints by hand** on a character whose legs bend in the wrong place: drag a hip and a knee, then **Make a rig with these joints** and compare the two.
4. Play **Walk**, **Jog**, **Start walking**, **Stop walking**, **Walk to jog** and **Jog to walk** on a real character, from the side and the front. Do they look like a person? Copy the walk, save it, and in **Scene** try **Root motion** both ways.
5. In **Scene**, place that character and choose the motion as its **Clip source**.
6. A character with no skeleton: **Rig this character**, look through the poses, then **Use this rig** or refuse it.

## 7. Origin

The artist asked on 2026-12-28 what
[neko-animator](https://github.com/neko-legends/neko-animator) (MIT, Copyright
(c) 2026 Neko Legends) had to offer. Dragging a limb by its end and measuring a
motion's faults come from there as ideas; the foot, floor, jump and loop limits
follow its motion inspector's. No code was copied. Its retargeter was left
alone, because retargeting is the compiler's.

A09's walk and jog adapt curves from
[Gait Motion](https://github.com/na-bey/gait-motion) (MIT, Copyright (c) 2026
Gait Motion contributors), whose notice is in
[THIRD_PARTY_NOTICES.md](../../THIRD_PARTY_NOTICES.md). The planted feet, the
start and the stop, and the toes are this repository's own.
