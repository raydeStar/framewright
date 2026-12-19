# Scene motion golden vectors

`scene-motion.golden.json` holds the cases both scene-motion implementations
must reach: `SceneMotion` on the server (`src/StoryboardStudio.Api/Services/SceneMotion.cs`,
checked by `tests/StoryboardStudio.Api.Tests/SceneMotionGoldenVectorTests.cs`)
and `sceneMotion.ts` in the viewport (`src/storyboard-studio-web/src/sceneMotion.ts`,
checked by `src/storyboard-studio-web/unit/sceneMotion.test.ts`). Every expected
number was worked out by hand from the rules below. Neither implementation
produced them, so a change to either one that moves a number is a change to
the contract and needs a new case, not a new expected value.

Distances are metres, times are seconds, angles are radians. The tolerance is
1e-9.

## The clock

A binding has a trim-in `start`, a trim-out `end`, a `speed` and a `loop`
switch. The same clock serves both motion versions.

- Scene time `t` must be finite and zero or more. Anything else is refused.
- `e = t · speed`. A speed that is zero, negative or not finite counts as 1.
- `span = end − start` must be more than zero.
- **Loop.** `within = e % span`, the truncating remainder (C# and JavaScript
  `%`, C's `fmod`). `cycle = round((e − within) / span)`. `clipTime = start +
  within`. The phase is `Playing` in cycle 0 and `Looping` after it. The exact
  seam belongs to the next cycle: at `e = span` the clip is back at `start`
  in cycle 1.
- **No loop, `e ≤ span`.** `clipTime = start + e`, phase `Playing`. The end
  itself is still playing.
- **No loop, `e > span`.** A strict sample (the `motion-sample` API) refuses
  with "This object's clip runs for X seconds at its own speed." A scene
  evaluation holds the end: `clipTime = end`, phase `Holding`. This is how a
  shortened clip sits inside a longer shot.

## Keys

Keys follow glTF. Before the first key a channel has the first value, after
the last key the last value. Between keys a `LINEAR` channel interpolates;
a `STEP` channel takes the last key at or before the time, so a time exactly
on a key takes that key's value.

## The root

The root is the skeleton's shallowest joint. `T(c)` is its translation at clip
time `c`, in skeleton space, and `rest` is its rest translation.

**Version 2, scene motion** (every binding made since scene motion):

- The pose keeps the clip's height and removes its ground travel, sway
  included: the root is posed at `(rest.x, T(c).y, rest.z)`.
- Travel is measured from the trim-in: `d = XZ(T(c) − T(start))`.
- `rootMotion: "Hold"` plays the clip in place. The object stays where it was
  placed.
- `rootMotion: "Offset"` advances the object. `D = XZ(T(end) − T(start))` is
  one pass's travel. The local offset is `cycle · D + d`, so a moving loop
  keeps the distance it has covered and a held end keeps `D`.
- The object's scene position is `p + R(s ⊙ offset)`. `R` is the object's
  rotation as Euler XYZ (`Rx · Ry · Rz`, as three.js composes it) and `s` its
  scale. The object's orientation and scale are applied once, here; nothing
  else rotates or scales the travel.
- A joint's world position is `p + R(s ⊙ (joint + offset))`, with the joint
  taken from the pose above in model space.

**Version 1, legacy** (every binding saved before scene motion):

- The root keeps its clip translation exactly as keyed, ground travel
  included. Nothing is measured from the trim-in.
- The object stays at its saved transform, for `Hold` and `Offset` alike.

That is how the viewport drew, captured and rendered every legacy still and
take. A legacy binding keeps version 1 until the artist chooses "Use scene
motion"; nothing upgrades it automatically.

## Known limits

- The root's parents that are not joints (an armature node) are assumed to
  carry no transform. That holds for every fixture here; it has not been
  checked for compiled characters.
- Root rotation stays in the pose. No yaw is taken out of the clip.

## Cases

Each case names a track, a binding `{start, end, speed, loop, rootMotion,
motionVersion}`, an object `{position, rotation, scale}`, a time and a mode
(`strict` or `scene`). It expects either `{error: true}` or the clip time,
cycle, phase, root pose, object position and the pelvis (root joint) in the
scene.
