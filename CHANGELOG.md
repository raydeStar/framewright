# Changelog

## Unreleased

### License
- Framewright is now licensed under the MIT License, with matching .NET and
  npm package metadata.

### Rig & Animate
- **A new Animate page.** Pick a character, give it a skeleton, bend it through
  test poses to find weak spots, and make it move by dragging its hands, feet
  and hips. What you save is an ordinary motion that scenes can use.
- **Assistants can animate too.** Connected over MCP, one can pose a character,
  look at it from several sides, measure sliding feet and stretched skin, and
  save a motion for you to review.
- **Fix a rig by hand.** Drag a knee, a hip or any other main joint to where it
  belongs and make a new rig from it. The old rig stays until you accept the new
  one. This needs a Reference Asset Compiler that takes placed joints.
- **Find every joint again.** A character that already has a bad skeleton can be
  rigged afresh from the version without one.
- **Something's wrong.** Write down what looks off, and the note keeps the pose,
  the moment and the side you saw it from. An assistant reads the same notes and
  can answer with joints for you to try.
- **The rig check notices misplaced hips.** Hip joints built partway down the
  thigh, which look like a second knee, are now called out.

- **A walk and a jog that go somewhere.** Animate has six new stock motions:
  walk, jog, start walking, stop walking, walk to jog and jog to walk. They fit
  any humanoid and join end to end. The feet stay planted, and the view follows.
  In a scene, **Root motion** decides whether the character crosses the ground
  or stays on its mark. Copy one to change it.

### Easier to start with
- **Empty screens say what to do next.** A shot with no picture offers to
  sketch it or set up image generation. The empty References board, 3D stage
  and Asset library each name their first step.
- **World warns about its starter text.** New projects begin with World text
  written for one particular film, and it is sent with every picture. World
  says so until you change it, and an empty Board links there.
- **Plainer names.** *Local studio* is **Settings**, *Edit intent* is **Edit
  shot**, *Version stack* is **All versions**, *Video endpoints* is **Video
  frames**, *Continuity preflight* is **Checks before approval**, *Project
  contract* is **Film format**, and a reference has a **Description** and a
  detail that **Must never change**. The approval checks and the delivery to-do
  list say what is missing in ordinary words. What they check is unchanged.
- **Settings says which generator to pick**: where each one runs, how you sign
  in, and which one charges for each picture.
- **Asking for a change starts with an empty box.** It used to hold a stand-in
  sentence that would have been sent as your instruction.
- **Nothing cut off.** Review shows the whole picture and every button on an
  iPad. Dialogs keep their buttons in view, and codes, counts and headings no
  longer fall back to a serif font on Windows.
- **Nothing covered up.** On an iPad, *Director Mode* no longer sits on top of
  *Next* on the model page. A failed job's notice no longer covers the Quick
  review buttons. With the iPad on its side, the shot page shows the box where
  you describe a change, which used to be cut off.
- **Nothing moves under your finger.** On a tablet, the scene page's object
  list appears together with the 3D view above it. Before, the list came first
  and dropped when the view arrived, so a tap could miss its object.
- **Easier to read.** Sound clips keep their name on one line, clear of the
  waveform. The blank sketch page's hint shows up against its dark stage.
  Search says *Approved* like every other screen. *Approved* is always green on
  a reference card, and amber is kept for things that need you.
- **Tidier.** Drop-downs, file pickers and close buttons look the same
  everywhere, in every browser, and the Asset library's cards are quieter.

### Review
- **Quick review.** The asset library's **Quick review** button opens one
  asset at a time, Pending first. **A** approves and **X** sends back, each
  moving straight on to the next; the arrows move through the list and **Z**
  undoes the last decision. Feedback is optional, in a box under Send back.
  **Copy list** puts the sent-back assets on the clipboard, one line each.
- **Sound review.** A new **Sounds** page reads a MOSS sound list and every
  `sfx-manifest.json` under the chosen folders. Each sound plays as it
  arrives, with its waveform, prompt, length and takes. **A** accepts the take
  that is playing, **X** rejects the sound, **N** writes a note that saves
  with either, and **↑/↓** or **1–9** switch takes. Sounds on the list that
  MOSS has not made yet show as not generated. A rejected sound with a newer
  take reads as Pending again, answering the rejection. **Export accepted**
  copies each accepted take as `SFX_<Name>.wav` (or `MUS_<Name>.wav`) into a
  chosen folder, never inside an Unreal project, with `approved-sfx.json`
  beside them. Decisions use the asset review values and are read at
  `GET /api/sfx-review`.

### 3D models
- **Props from Pixal3D.** Model generation can make a prop with Pixal3D
  (`engine: "pixal3d"`), the route the owner chose for props. The steps are:
  - Pixal3D's own game mesh and dense mesh, levelled at the real size;
  - an 8192 sheet for a hero, painted in sections;
  - the reference picture itself laid onto the faces it shows, so the model
    carries the picture's own scratches and colour, not the painter's guess;
  - occlusion and the dense mesh's shape baked into the maps;
  - 8192 JPEG for the browser.

  It is offered only where the compiler can run every stage of the route, and the
  panel defaults to it there. `seed` picks another design and `up` says how the
  piece stands.
- **Revisions compare in place.** Flipping between revisions of one model keeps
  the inspection camera where it was left, so the same spot can be compared
  up close. A revision whose size differs by more than a quarter is framed
  afresh, and another asset always is. Paint, wireframe and channel are kept
  too.
- **One channel at a time.** The model view can show base colour, normal map,
  roughness or metalness alone and unlit, beside the usual lit view, so a
  fault seen when lit can be traced to the map it lives in. Data maps show
  the value the file holds. Each channel is a stand-in that shares the file's
  textures; the file's own materials are never edited, and Lit puts them back.
- **Blender is found for you.** When no Blender is configured, Framewright uses
  the `BLENDER` or `RAC_BLENDER` environment variable, then `PATH`, then the
  usual install places for the system: Program Files (newest version first),
  every Steam library, the Microsoft Store app, `/Applications` on macOS, and
  `/usr/bin`, `/snap/bin` and Steam on Linux. A found Blender is used only if it
  answers `--version`. It is passed to the compiler as `--blender`, exactly like
  a configured one, so receipts still name the exact executable. The model
  panels show which Blender is in use, its version, how it was found, and how to
  choose another. Blender stays optional, and a configured path is always used
  as given. See [Setting it up](docs/REFERENCE_ASSET_COMPILER.md#setting-it-up).
- **Auto runtime budgets.** **Prepare for runtime** defaults to Auto: the
  Reference Asset Compiler decides the triangle budget from what the model is
  and how big it is (`rac budget`, and `--triangle-budget auto` on the reduce
  stage), and the panel shows its answer before anything runs. The Geometry
  panel shows the budget beside the triangle count. A typed number is still one
  step away. With a compiler that cannot decide, there is no suggestion and the
  artist types a number; the old fixed 10,000 default is gone.
- **Generated models are budgeted before they are painted.** With a compiler
  whose remesh decides budgets (9af58b3 and later), generation sends
  `--triangle-budget auto` and the model's name (a hero also `--role hero`), so
  the painter paints the final mesh. Older compilers still get 20,000 / 80,000.
- **Large props painted in sections.** A hero is asked whether it is a figure,
  an animal or a prop. A prop gets no head pass, which left a hard line across
  the top of a mast, and with a compiler that offers `paint-sections` a large
  one is painted again in sections of about half a metre, on by default, with
  the cost said before anything is queued. **Paint in sections** does the same
  for a model already in the library, from its linked picture, as a revision
  beside it; it refuses in one sentence when there is no picture, more than one
  material, or less than 1.2 m to gain from. See
  [Painting a large prop in sections](docs/REFERENCE_ASSET_COMPILER.md#painting-a-large-prop-in-sections).

### Scene setup
- **Stand-ins by hand.** The scene inspector has a stand-in kit: a person, a
  box, a cylinder, a sphere, a floor, and a wall, placed on the floor where
  the camera is looking. A stand-in's size is edited in metres. Stand-ins
  previously came only from an agent's blockout plan.
- **A posable person.** The person stand-in is a simple jointed figure at a
  chosen height, in one of nine poses named like the Sketch blocking kit's.
  Every pose rests on the floor. The pose is saved with the scene, carried
  in working packages, and frozen into scene stills.
- **Image cards.** Any library picture can stand in the scene as an upright
  card in the picture's own shape, unlit, with transparency kept for
  cutouts. A card cites the picture by id and content hash, a still waits
  for the picture before capturing, and the library counts the card as a use.
- **Handles in the view.** A selected object shows move, rotate, and scale
  handles, with snapping, Drop to floor, and Focus. Handles edit the working
  scene; Save is still the only write. Dragging empty space still orbits.
- **Look through the shot camera.** Shot setup can show the view from the
  shot camera with the delivery frame outlined. Orbiting there moves only the
  shot camera, and a narrow stage widens its view so the whole frame fits.
- **Agents can plan people and cards.** A browser agent's blockout plan can
  propose a person stand-in in any of the nine poses and an image card showing
  a picture from the active project. The plan names both for review, and Build
  makes the same objects the artist would place by hand. A card citing anything
  but this project's image is refused and nothing is staged.
- **Agents can find the pictures to put on cards.** A new read-only browser
  tool, `search_project_images`, lists current, non-archived images in the
  active project, twenty at a time, with id, name, content hash, and size. An
  agent can now put any library picture on a planned card, not only the
  selected reference. Searching imports, places, and generates nothing.
- Three schema migrations back up the database first: v22 and v23 add one
  nullable column each to scene objects, and v24 adds a pose and a card picture
  to blockout plan objects.

### Library review
- **Approve or send back any asset.** Images, models, video and audio each
  carry a per-revision decision (Pending, Approved, Changes requested) with a
  short reason and a time, set from the panel the asset opens in. Cards show it
  and the library filters by it. A new revision of something sent back starts
  Pending and shows the send-back it answers. See
  [Review](docs/ASSET_LIBRARY.md#review-approve-send-back-and-notes).
- **Review notes on every kind.** Images keep their pins; video and audio notes
  can mark a moment, shown along the player's timeline; model notes can keep
  the orbit camera they were written from; any of those can be about the whole
  asset instead.
- **Ship to game.** Ship a collection, or a picked selection, of approved assets
  to a game project as an engine-neutral bundle: the current revision's files
  plus `framewright-bundle.json` (schema `framewright.bundle.v1`: asset and
  revision ids, kind, collection, file, SHA-256, measured size and triangle
  count for models, tags, notes and the review decision). It goes to a
  destination named in `Integrations:Shipping:Targets` as a new timestamped
  folder (never over an earlier one), or downloads as a zip. Only approved work
  ships unless pending work is included; sent-back work never does. See
  [Shipping to a game](docs/GAME_BUNDLE.md).

### Fixes
- **A restart no longer loses a job ComfyUI already has.** A job already with
  ComfyUI when Framewright restarted could stop with "Nothing was submitted" if
  ComfyUI was still starting, and Retry would then render it again. The job now
  waits for ComfyUI and collects its own result. If ComfyUI never answers, the
  job says its outcome is unknown and Retry asks about the same job first. This
  covers images, video, Follow blockout motion, Cut out and New angle.
- **Back and Forward step between workspaces.** The browser's Back button left
  the studio. It now returns to the last workspace, shot or reference, and
  closes a drawing or the music window left open over the one it leaves.
- **3D views draw again after a graphics reset.** A driver update or reset left
  the scene and model views blank until the page was reloaded. They now say what
  happened and draw again, or offer **Reopen view**. A still can no longer be
  rendered blank while the view is lost.
- **Imported reference pictures have readable names.** A picture brought in from
  the authority library is named like `Remora · reference v1` instead of
  `Library import · 1a2b3c4d`. Pictures already imported keep their names.
- **A turned or scaled part now swings on its own hinge.** A rigid part's
  pivot is entered "in this object's own space", but the scene and the
  service both read it as an offset in scene axes, ignoring the object's
  turn and scale. A door turned a quarter about Y swung about a point a metre
  off its face, and its real edge travelled two metres. The pivot and the
  swing axis are now the object's own, in the view, in stills and takes, and
  in the motion sample.
- **Saved scenes and finished stills keep the swings they have.** Opening a
  workspace or importing a project package from before this change moves each
  saved swing onto its object's own hinge only where a pivot plays it just as
  before, so the pivot fields can show new numbers for the same movement. A
  swing no pivot reproduces keeps the old rules, says so under its pivot, and
  has **Use the object's own hinge** for when you want to change it. Finished
  stills are never rewritten and are described in the same words. The database
  is backed up first. Reload any Framewright page left open during the update,
  because the old page would draw some of these swings in the wrong place.
- **Stand-ins of one kind no longer share a colour.** Stand-in colours came
  from a running sum of the name, which put "Box 1" and "Box 2" a degree
  apart. A mixed hash now spreads them across the wheel.
- **The scene toolbar no longer covers the stage on a tablet.** On narrow
  screens the toolbar sat 12 pixels over the bottom of the 3D view.
- **Confirmations are no longer lost.** A message that arrived just as the
  previous one expired could be cleared with it and never appear, such as
  "... queued. It keeps going if you leave this screen." right after an
  import. And when two library changes overlapped, the older one's message
  could land last and replace the newer one, so sending an image back and
  then importing its next revision ended on the send-back. Each message now
  stays its full time, and the latest change is the one announced.

## 0.1.0 — 2026-09-24, first release

The first Framewright release: a local-first production workspace for a trusted
Windows workstation, from a described shot through images, 3D scenes, animated
takes, sound and export. Status of every claim below is recorded in
[docs/goals/mvp-release.md](docs/goals/mvp-release.md); live-provider and human
checks are in [docs/RELEASE_EVIDENCE.md](docs/RELEASE_EVIDENCE.md).

### Getting started
- A portable Windows zip. Extract it and double-click **Framewright Studio.exe**.
  It starts the studio hidden, opens the browser, and explains a failed start in
  a dialog. **Stop Framewright.cmd** stops it. There is no PowerShell or
  execution-policy bypass on the everyday path.
- A new project needs only a name and a picture format (Widescreen HD or 4K,
  Cinema scope, Vertical, or custom). It opens as soon as it is created.
- A fresh studio opens on a labelled sample project to explore, with demo art
  shown only there.
- A shot starts from a sentence and a length in seconds. Camera, action and
  references are optional details.
- Image and video generation are switched on inside the app, in
  **Production setup → Image and video generation**, including a ComfyUI address
  test. A switched-off route says so before you press it, and nothing is sent
  anywhere until you turn it on.

### Creative work
- Shots, immutable versions, pinned feedback, candidate comparison and approval.
  A new version never silently replaces approved work.
- Director Mode: point at a frame or a scene object and describe intent. A
  browser agent can propose a change, which you review and apply. Proposing
  never generates or saves anything by itself.
- 3D scenes. Generate a static prop from a reference image through the Reference
  Asset Compiler, prepare it (runtime reduction, culling, texture compression,
  resurfacing), and place reusable revisions. Block a scene out from a reference,
  and replace one stand-in without moving anything else.
- Rig a prepared humanoid (UE5 Manny profile) as a candidate revision, review how
  it bends in a pose suite, and accept it. Bind compatible clips, and give rigid
  parts pivot motion.
- Render a scene still into ordinary shot review. Once it is approved, render an
  exact-frame animated take encoded with FFmpeg.
- Separate dialogue, voice and music lanes, with sequence assembly and an
  independent audio mix export.

### Safety and recovery
- Confirmation before discarding a draft or leaving an unsaved scene. A broken
  view recovers without losing the rest of the studio.
- Editable project export/import with fresh identities and verified content.
  Verified backups, with an offline restore tool in the package.
- Loopback-only by default. Provider credentials stay server-side, and the ignored
  workstation settings are never packaged.

### Known limits
- Unsigned build: Windows SmartScreen asks for confirmation on first launch.
- 3D generation and rigging need a separately installed Reference Asset Compiler
  and Blender; local voice and music need their own workers.
- The direct OpenAI key lane, YuE2 music and paired-tablet review are previews.
