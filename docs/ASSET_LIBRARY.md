# Framewright Asset Library

## Product decision

Framewright uses a production media-pool pattern rather than exposing filesystem folders. One canonical, content-addressed asset can be tagged, placed in a manual collection, found through smart views, attached to shots, and archived without copying or moving its source bytes.

This combines established production patterns:

- DaVinci Resolve's Media Pool uses bins, Smart Bins, metadata, search, and multiple views while keeping source media distinct from organization.
- Adobe Premiere organizes source items in bins and exposes metadata for discovery rather than requiring destructive file operations.
- Frame.io keeps historical versions available and makes selection/review explicit instead of silently replacing evidence.

Primary references: [DaVinci Resolve Media](https://www.blackmagicdesign.com/products/davinciresolve/media), [DaVinci Resolve Edit](https://www.blackmagicdesign.com/products/davinciresolve/edit), [Adobe Premiere bins](https://helpx.adobe.com/ca/premiere/desktop/organize-media/file-organization/organize-bins.html), [Adobe metadata](https://helpx.adobe.com/premiere/desktop/organize-media/edit-metadata/metadata-in-premiere.html), and [Frame.io version stacking](https://help.frame.io/en/articles/9101068-version-stacking).

## Artist workflow

Before the first shot, the board shows up to four recent images and a shortcut for each kind of asset in the project. The counts follow current, unarchived revisions and refresh when another client adds an asset.

Open **Assets** from any project, including an empty one. **Create** groups the tools by Picture, Sound and Production. **New & updated** lists recent additions. Press **Ctrl+K** or **Cmd+K** to find a tool, shot, current asset name or tag in this project.

### Start with one picture

Select a revision in **Assets → Images**. The **Use this image** panel names its version. You can also start **Image to video** or **Image to 3D** on the board and import a PNG or JPEG there.

| Goal | What happens next |
| --- | --- |
| Image to video | Describe the motion and choose the length. **Add shot and set up video** saves a draft shot from this exact revision and opens the render settings. Closing those settings keeps the shot. Rendering needs a separate action. |
| Image to 3D | Choose real size, detail and applicable options. The compiler reports availability before you can queue work. **Back to image tools** returns to the same revision. |
| Draw over | The image becomes a tracing underlay. **Save to Assets** opens a flattened PNG. The source stays intact. |
| Cut out or New angle | Check the selected tool's settings, prerequisites and destination before submitting. |
| Guide an existing shot | In **Use in production**, select a shot and choose **Add**. This attaches an image guide. |

### Draw without a provider

Open **Create → Drawing pad**. Use **Files** for a new canvas or another drawing from the project. Choose **Layers** for the brush controls or **Image settings** for generation. Standalone drafts live in this browser on this device. Clearing site data removes them. **Save to Assets** keeps a flat PNG in the project. **Download PNG** saves a local copy.

| Control | Shortcut |
| --- | --- |
| Brush, eraser, eyedropper | B, E, I |
| Line, rectangle, ellipse | L, R, O. Hold Shift to constrain the shape. |
| Text, select a blocking object | T, V |
| Pan, fit | H or hold Space and drag, then 0 to fit |
| Adjust brush size | [ and ] |
| Undo, redo | Ctrl+Z, Ctrl+Shift+Z. Use Cmd on Mac. |

The eraser works only on the selected ink layer. Hiding a layer excludes it from the PNG. Text and blocking objects remain separate from the ink. The grid, selection handles and zoom stay out of exports. Shot sketches continue to save their editable content to the studio.

### Organize and reuse assets

1. Use a smart view for All assets, Images, Music & audio, Video takes, Authorities, or Archived.
2. Search name, tags, notes, or provenance. Sort by newest, name, or type and switch between grid and list views.
3. Create optional collections for scene, location, episode, editorial purpose, or any other artist-owned grouping. On desktop, drag an asset onto a collection. On touch, use the collection field in Asset details.
4. Import supported media or create it in context:
   - Image creation launches the same composition workspace used by shots, with its subject set to `Asset`. The artist can begin from text alone, draw on the pencil canvas, add text, use an existing image as an underlay, or combine those inputs. The result returns to the library and never occupies or advances a shot approval slot.
   - Existing shot frames, authority images, and ordinary library images appear in one visual-reference picker. A shot is therefore reusable as generation context without being converted into an asset or mutating its history.
   - Music creation happens in Sequence → Music as `intent → composition → ABC → YuE2 render`. Lyrics, structure, tempo, key, chords, melody intent, and advanced ABC remain editable. Every save creates a revision, and every render stays associated with that exact revision before entering the audio asset library.
   - Video files can be imported, previewed, organized, and attached to a shot as reviewable takes. Video generation still begins from a ratified final in the Shot workflow.
5. Edit display name, collection, tags, and notes in the inspector. Source filename, size, dimensions/duration, provider source, and content identifier remain provenance facts.
6. Attach an asset to a named shot as an Image guide, Video take, or Audio cue. The Shot Media tab shows those placements and can remove them without deleting the asset.
7. Archive unused media non-destructively. Archived media remains recoverable and searchable through the Archived smart view.

Authority images appear in the same workspace for discovery, but continue to use the immutable authority version editor. A normal image guide cannot silently become character, wardrobe, location, prop, or style canon.

Importing a reference from the authority library, or pulling a newer library version, adds its picture to the project as an asset named the way the pickers label it: `Name · reference vN`, with the project's own name and version number (for example `Remora · reference v1`, even when the library is further along). If the project already holds those exact bytes, that asset is reused and keeps its name. Pictures imported before this naming keep names like `Library import · 1a2b3c4d` (a short content hash). They are not renamed automatically; rename them in the inspector if they are hard to tell apart.

## Review: approve, send back, and notes

Every asset revision (image, model, video, or audio) carries a review decision
that only a person sets: **Pending** (the default), **Approved**, or **Changes
requested**. The panel the asset opens in has **Approve**, **Send back** (which
asks for a short reason in place), and **Back to pending**. Cards show the
decision as a chip, and the library's review filter narrows to Pending,
Approved, or Changes requested.

- A decision belongs to one revision. A new revision is a new record, so it
  starts Pending; if its parent had been sent back, it shows "Answers a
  send-back" with the reason it was sent back for (and so does a further
  revision of an answer nobody has judged yet). The sent-back revision keeps
  its decision as history.
- Decisions are recorded in the audit log and travel with portable project
  exports. `POST /api/assets/{id}/review` with `{ "decision", "note" }` is the
  one way to set one; nothing automatic calls it.
- Review notes work on every kind. Image notes stay pinned to a point. Video and
  audio notes can be attached to the moment that was playing (shown as markers
  along a timeline under the player; clicking one goes back there). Model notes
  can be attached to the orbit camera they were written from (clicking one puts
  the camera back). Any non-image note can instead be about the whole asset.

Tags and notes are still free-form; they are no longer needed to stand in for
"sent back" or "approved".

## Ship to game

Approved work leaves Framewright as an engine-neutral bundle: **Ship
collection** in a collection, or **Select** cards and **Ship to game**. The
dialog lists what will ship and what stays (pending, sent back, archived), lets
pending work go too, and writes either a new timestamped folder under a game
destination configured on the workstation, or a zip. Nothing already shipped is
written over. The bundle layout, the `framewright-bundle.json` schema and
importer guidance are in [Shipping to a game](GAME_BUNDLE.md).

## Domain and trust rules

- `AssetRecord` is the canonical project-scoped media object and stores editable library metadata alongside immutable source facts.
- `AssetCollectionRecord` is an optional manual bin. Deleting it requires that it be empty and never deletes asset bytes.
- `AssetPlacementRecord` joins one asset to one shot and role. The service constrains roles by media kind.
- Smart views are computed queries. They do not duplicate records.
- Archive is reversible. Physical content remains in the content-addressed store because another manifest, shot, or historical version may cite it.
- Provider generation remains server-side. The explicit Generate click authorizes that image call; no secondary feature toggle or packet confirmation is required. The browser receives no API key, ComfyUI graph, or arbitrary filesystem path.
- `GenerateAssetImageRequest` is an asset-scoped command over the same curated `IGenerationAdapter` boundary used by shots. It carries a name, creative brief, route, optional composition image, and up to eight reference asset IDs; it deliberately carries no shot ID.
- The browser owns only ephemeral editing state. The API validates adapter capability, reads content-addressed inputs, performs the provider call server-side, imports the result, and returns an `AssetSummary`.
- GPT Image receives selected reference images as image inputs. ComfyUI reference capacity is discovered from the selected allowlisted workflow: Framewright binds the supported direct image slots, prioritizes character identity and spatial pins, and carries remaining authorities as locked text instead of pretending every graph has identical conditioning support.
- Tests use isolated data roots and the local proof boundary. They never submit to the artist's ComfyUI queue.

## Shared generation architecture

The reusable abstraction is the generation subject, not a generic form or a fake shot:

- `Shot` supplies version, approval, continuity, authority, and candidate-promotion semantics.
- `Asset` supplies library name, optional composition, selected visual references, and asset-import semantics.
- Both subjects use the same canvas, text tools, provider-route selector, workflow identity, progress treatment, and generation adapters.

React keeps the active asset draft in `App`, the nearest common owner of the Asset Library and composition workspace. The library launcher creates a typed `AssetGenerationDraft`; the shared editor consumes it; the API returns the created asset. This avoids parallel copies of prompt, route, and reference state while keeping the two domain outcomes explicit.

This direction follows established patterns: Adobe Firefly Boards lets artists combine canvas content and select existing canvas images as generation references; Autodesk Flow Production Tracking links reviewable Versions to either Shots or Assets instead of flattening both entity types; React recommends one owner for shared state. See [Firefly Boards](https://helpx.adobe.com/firefly/web/create-mood-boards/firefly-boards/create-mood-boards.html), [Flow Production Tracking entities](https://help.autodesk.com/view/SGSUB/ENU/?guid=SG_Producer_pr_project_tracking_pr_entities_html), and [React: Sharing State Between Components](https://react.dev/learn/sharing-state-between-components).

## Responsive behavior

Desktop uses a three-pane layout: navigation/bins, media browser, and inspector. Tablet turns the bins into a horizontally scrollable filter strip and the inspector into a dismissible sheet. Every operation available through drag-and-drop also has an explicit control for pencil, touch, keyboard, and accessibility use.

## Deliberate boundaries

- No generated background music is embedded in image or video prompts.
- The Asset Library is not a replacement for the sequence audio editor; it supplies reusable source media to it.
- Filesystem folder mirroring, automatic duplicate cleanup, AI auto-tagging, proxy generation, and waveform background indexing are future capabilities, not shipped behavior.
- Voice-profile consent and reusable voice identity remain in the separate voice domain; importing an audio file does not create a clone profile.

## Director Mode for library assets

Every image, model, video, and audio card has a **Director Mode** shortcut. The
same toggle appears inside its inspector. Full view hides the surrounding library
and detail rails; **Exit Director Mode**, Escape, or returning to the library
restores them. The workspace stays mounted, preserving the selected revision,
model orbit, playback position, review pins, and unsaved metadata.

The existing shot and scene Director Mode controls continue to work. Browser
`get_director_context` now identifies the displayed library asset revision and
content hash, including an older revision. It no longer falls back to the last
shot when another workspace is open. Image observations include saved review
notes and refuse stale tokens; comparison views ask for a single view first.
Model/video/audio context identifies stored media, but does not claim to capture
the inspection camera or playback frame. No new approval or generation action is
exposed by these read tools.
