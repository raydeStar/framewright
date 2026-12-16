# From a picture to a production decision

## Scope and checkpoint

Implemented on `feat/studio-workflow` against `b0c561b`. The working studio can be used with a keyboard, mouse or touch, with or without a connected agent. The release decision remains open.

* **Start** on the board or use **Create** from another workspace. A project without shots shows recent images and shortcuts to its populated libraries. This view follows asset events from other clients. **Ctrl+K** searches for a tool, shot or current project asset.
* **Keep the source** when moving from an image to a draft shot, model settings, drawing underlay, subject cutout or alternate angle. Motion setup saves a draft only on explicit confirmation. Dispatch, model generation and review decisions remain separate.
* **Work on sound** from the Sounds page, including takes, composition and effect sources. Open the library, a composition or a scene without requiring an unrelated first shot. A single shot revision in Review shows one image.
* **Draw** on named local canvases or a saved shot sketch. The pad has brush and layer controls, constrained shapes, an eyedropper, pan, zoom, a grid and PNG export. Layer visibility and erasing affect the export. Text and blocking objects sit above ink. The [artist guide](../ASSET_LIBRARY.md#artist-workflow) covers controls and persistence.

## Adding a feature

Register a tool in `src/storyboard-studio-web/src/studioTools.ts`. Supply a category, plain-language label, description and search terms. Mark image consumers with `source` and mark a recent addition with `fresh` to feature it under **Updates**. Wire the destination in `openTool` in `src/App.tsx` and cover it in a project with no shots. Test the exact input revision, cancellation, a missing provider and what is saved. No automatic provider execution belongs in navigation.

## Verification

The test studio used disposable data on Windows with .NET SDK 10.0.203, Node 22.15.0, desktop Chromium and tablet WebKit. Providers were disabled or served by local fixtures.

| Check | Observed result |
| --- | --- |
| Full verification started at `094dfec` | Release build, 584 .NET tests, 161 web tests, launcher, backup, configuration, release script and dependency checks passed. Python ran 42 cases with one skip. The browser run returned a failure after 272 passes, 8 skips and 4 failures. |
| Diagnosis | Chromium could not read the generated fixture at a 262-character Windows path, reproduced independently of the app. The original test passed on a short path. Two browser checks caught a changed background in the music editor. Tablet WebKit reported an interrupted sketch request on reload. The original color was restored and preparation now compares the exact submitted state, preventing a redundant save when an absent ID returns as null. |
| Focused replay at `0b16860` | Web source checks, 161 unit tests and 40 of 40 focused Playwright cases passed from a short Git archive. This includes all four earlier failures, first run, drawing files, source handoffs, disabled generation, the model fixture, keyboard search, composition, director view and a new regression that counts sketch writes and confirms the next edit still saves. |
| Visual and access checks | Inspected the board, tools, image and motion settings, sound, drawing controls and narrow layouts. Three imports from a separate client appeared without reloading. Verified empty shot and reference tab targets with axe on Chromium and WebKit. Inspected request counts in both browsers. |
| Native launch | Started the committed source on loopback with the workstation library after checking for active jobs and verifying a SQLite snapshot. A read-only check confirmed the expected board, populated libraries and four loaded previews at 1440 px in Chromium and 600 px in WebKit. The app made no write requests in either check. |

## Limits and recovery

No dependency, schema or provider setup changes. Shot sketch JSON accepts optional layers and brush properties. Legacy sketches still load. Back up studio data before a downgrade and avoid re-saving layered sketches with older clients that cannot preserve their metadata. Standalone editable drawings use local site storage scoped to the project and browser. Clearing that storage removes those drafts. A PNG saved in Assets is flat.

No paid generation, GPU production run, physical pencil check, packaged deployment or human visual acceptance was part of this pass. The production web build still reports a bundle-size advisory. The full verification command should be run again from a short checkout before release.

[Drawing pad](../screenshots/studio-pad.png) · [Image tools](../screenshots/studio-image.png) · [Motion setup](../screenshots/studio-video.png) · [Updates](../screenshots/studio-updates.png)
