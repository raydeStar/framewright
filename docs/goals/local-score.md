# Local instruments in Framewright

The optional CPU engine turns a lead sheet or explicit events into a reusable performance. Each take belongs to an immutable composition revision. A different mix creates a take on that revision. A new arrangement creates another revision. The project retains the audio, the notes, and the settings used for each take.

## Run on a local workstation

This preview is disabled by default. It needs a trusted absolute path to Python 3.11 or newer with NumPy, SciPy and SoundFile including libsndfile. The tested interpreter was Python 3.11.9 with NumPy 2.3.5, SciPy 1.17.0 and SoundFile 0.13.1. Verify an existing environment before starting Framewright. No tool in this lane installs packages, instruments or weights.

From a source checkout with a built web client and restored backend, run the following in one PowerShell session.

```powershell
$env:LocalScore__Python = (python -c "import sys; print(sys.executable)")
& $env:LocalScore__Python -E -B -P tools/score/score_tool.py probe
if ($LASTEXITCODE -ne 0) { throw "Check the local score runtime." }
$env:LocalScore__Enabled = 'true'
dotnet run --project src/StoryboardStudio.Api --no-restore --no-launch-profile --urls http://127.0.0.1:5179
```

Use a free loopback port. The published native app includes the Python source under `tools/score`. The same two environment variables work when launching the published app. Clear the enable flag to disable new work. YuE2 has its own setup and authorization. No service, GPU, online account or sample library is needed for synthesis.

## Write and compare

1. Open **Sounds → Compose music → Local instruments**. A direct link with `?music=local` opens the most recent local arrangement. Add `&composition=<id>` to reopen a specific score.
2. Set tempo, meter, key and sections. Enter one chord per bar, such as `Dm Bb F C/E`. The progression cycles. Enter scientific pitches with quarter-note lengths, such as `D5 A4/0.5 R/0.5 F5/2`. The melody repeats through the section. A blank melody generates a pattern from the harmony. Key labels the score. Changing the key alone does not transpose written pitches.
3. **Save local score** freezes the arrangement. Choose **Dry** and **Render locally**, then **Live room** and **Render locally**. Dry removes timing variation, the room send and stereo bus compression. Instrument processing stays active. To isolate room effects, start dry and increase only Room. Use **Recall this mix** to restore controls from an existing take.
4. Choose A and B and press **Play**. **Compare with project audio** measures a chosen reference from its start for the length of this score. It reads the project asset without modifying it. All sources start on a shared Web Audio clock and crossfade over 14 ms. Select the recordings before playing. Changing a file reloads the deck. Switching the audible side preserves playback time. If Web Audio decoding fails, a labeled raw single-file player remains available.
5. Export the active take or **Add to Music lane**. The FLAC master is stereo 48 kHz, 24-bit. Each 32-bit floating-point WAV part starts at sample zero after its instrument processing and fader, before the shared space and mix bus. Preserve relative levels in a DAW. At 48 kHz five full stereo stems use approximately 115 MB per minute per take, plus the master. Check disk space before long sessions.
6. Editing the lead sheet creates freshly arranged notes. Use the optional performance JSON for hand-written events. Earlier revisions remain accessible from the revision selector. **Open lead sheet in YuE2** shows the projected ABC. It contains chords and a sixteenth-note top line. It cannot carry all the independent instrumental events. Saving a normal YuE2 edit creates a separate revision.

## Interchange and boundaries

Use the normal studio session, active project and `X-Storyboard-Studio: 1` header for writes. The local CPU queue accepts a revision and explicit settings. Approval, application startup, planning and listening never dispatch a new performance by themselves.

| Request | Purpose |
| --- | --- |
| `GET /api/music/local/status` | Check the enabled interpreter and imports |
| `POST /api/music/local/plan` | Provide a music composition and optional score. Include compositionId and expectedRevisionId together on edits. |
| `POST /api/music/revisions/{revisionId}/local-render` | Freeze seed, gain map, room, timing and compression in the existing job queue |
| `POST /api/music/local/references/{assetId}/measure` | Measure a project recording with a body containing the desired number of 48 kHz frames |
| `GET /api/music/local/{renderId}/files/{file}` | Read score.mid, score.json, receipt.json or a named part WAV for this project |

A minimal plan body follows. Remove the score property for automatic orchestration.

```json
{
  "composition": {
    "title": "First light", "description": "Two voices", "style": "Chamber",
    "tempo": 96, "key": "D minor", "meter": "4/4", "performancePrompt": "Instrumental",
    "sections": [
      { "id": "a", "type": "duet", "bars": 1, "lyrics": "", "chords": ["Dm"], "melody": "D5 F5 A4/2" }
    ]
  },
  "score": {
    "version": 1, "tempo": 96, "beats": 4,
    "tracks": {
      "piano": [[0, 74, 1, 71, "pedal"], [1, 77, 1, 64, "pedal"], [2, 69, 2, 51, "pedal"]],
      "cello": [[0, 50, 1.98, 47, "arco"], [2, 53, 1.8, 58, "legato"]]
    }
  }
}
```

Each event is `[start in quarter notes, MIDI key, length in quarter notes, velocity, optional articulation]`. Valid tracks are piano, cello, guitar, bass and drums. Use standard kit keys such as 36, 38, 42, 46 and 49. The renderer supports up to six minutes, 1,800 beats, 14,000 events total and 8,000 events per part, subject to the aggregate duration and input size limits. The browser accepts up to 1.8 MB of performance JSON. Explicit notes must match the lead sheet tempo and length. MIDI format 1 exports 480 ticks per quarter note. Preserve the JSON for exact event timing and articulation tags.

```json
{
  "seed": 1729, "room": 0.41, "feeling": 0.78, "glue": true,
  "gains": { "piano": 0, "cello": -5.5, "guitar": -1.3, "bass": -1, "drums": -3.5 }
}
```

For offline reproduction use `python -E -B -P tools/score/score_tool.py plan input.json new-plan-directory`. Use `render` with a JSON object containing the resulting score and the settings above under `options`. Supply a fresh destination. In the application the job owns these paths. Each receipt includes the take settings, frame count, levels and SHA-256 hashes for the master, MIDI, JSON and individual parts.

## What to audition

- **Piano** uses velocity-dependent hammer spectra, stretched tuning, stiff strings, detuned unisons, register-dependent decay, pedal and damped releases. Compare soft attacks and exposed chord tails. Try pedal, dry and staccato.
- **Cello** shapes attack, pressure, vibrato onset, transitions, bow noise and body resonances. Use arco, legato, slide, spiccato and pizzicato. Legato uses the previous pitch only across close events. Large leaps and repeated attacks are useful tests for audible synthesis.
- **Guitars** vary pick position and timing per side and use oversampled nonlinear drive with distinct cabinet EQ. Alternate palm and open strokes. Check mono compatibility. Bass anchors the center.
- **Drums** combine pitched shells, a beater transient, snare wires, toms, hats, cymbals, lower velocity ghost notes and parallel compression. Test the groove at low playback levels.

The stereo room combines delayed reflections and a filtered diffuse tail. The instruments have different sends to preserve attack and depth. See [iZotope on mix depth](https://izotope.com/community/blog/what-is-mix-depth-how-to-create-front-back-space). A gentle linked compressor acts on the stereo mix. Loudness matching uses K-weighting, overlapping 400 ms blocks, absolute and relative gating and a 4× peak estimate. The listening target is −18 LUFS or lower for headroom, with a −1.6 dBTP design ceiling. These are audition settings. [EBU R 128](https://tech.ebu.ch/docs/r/r128v5_0.pdf) defines a different broadcast target. The reference path only attenuates for matching. It accepts mono or stereo project audio up to 160 MB and six minutes at 32, 44.1, 48, 88.2 or 96 kHz. A codec must be decodable by both the installed libsndfile and the browser.

## Optional libraries to evaluate separately

All current voices are synthesized. No sample engine, sample pack or proprietary plug-in is bundled. The in-process part override in the Python renderer is a future integration point. An SFZ backend still needs implementation, tests and approval before installation. [sfizz](https://sfz.tools/sfizz/) is a candidate library with partial SFZv2 support. Test actual mappings, license terms and supported articulations before selecting it.

| Priority | Candidate | Listening question |
| --- | --- | --- |
| 1 | [Salamander Grand Piano v3](https://github.com/sfzinstruments/SalamanderGrandPiano), CC BY 3.0, 16 velocity layers | Does the quiet register keep its attack and realistic release? Retain attribution. |
| 2 | [Karoryfer Bigcat Cello](https://sfzinstruments.github.io/strings/), CC0 | Compare slow bows and short notes. Evaluate recorded transitions separately. |
| 3 | [Shinyguitar](https://sfzinstruments.github.io/guitars/), CC0, 352 MB | Compare isolated pick attacks before the cabinet. Its archtop character may suit clean passages best. |
| 4 | [AVL Drumkits SFZ](https://www.bandshed.net/sounds/AVLDrumkits_SFZ/) | Compare softer alternating snare strokes, hat closures and cymbal tails. Review the [license](https://bandshed.net/pdf/AVL-Drumkits%20CC-BY-SA%20License.pdf) before redistribution. |

The paid [Embertone Blakus Cello](https://embertone.com/instruments/blakus-cello/) was listed at $99 and uses Kontakt Player. Its recorded legato transitions make it a useful comparison for long exposed phrases. This would require a separate proprietary host workflow. Audition the same written passages using open libraries before considering a purchase.

## Verification ledger

- Baseline `b0c561b`. Application revision `62e56ca` on Windows, .NET 10 and the Python environment above. No schema migration. Isolated test roots and loopback hosts, with external generation disabled.
- Six Python tests, 585 .NET tests, 161 web unit tests, web typecheck, lint, formatting and production build passed. Nine focused Chromium and tablet WebKit checks passed. The existing desktop-only frame-placement check skips tablet. Vite reported its large-chunk advisory.
- Native publish smoke tested through manual UI controls, including saving, rendering dry and room takes, reopening, playing, seeking, switching, accessing earlier revisions and downloading artifacts. Verified identical source start times for both takes and a reference on Chromium, including after seeking. WebKit coverage is layout and interaction. Physical-device audio remains unverified.
- Local job checks covered invalid controls, stale edits, active duplicate prevention, exact revision binding through a concurrent edit, persistence after restart, and blocked file names. Independent FFmpeg measurements checked integrated levels on renders and reference copies. These checks establish timing, reproducibility and technical levels. Listening approval remains with the artist.
- The full dependency-restoring release gate, installer, backup portability of the additional per-render files, live YuE2 dispatch and third-party sample-library playback remain outside this verification. This is an opt-in preview.
