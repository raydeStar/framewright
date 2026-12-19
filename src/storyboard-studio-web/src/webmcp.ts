import { studioApi } from './api'
import { IDENTITY_MODES } from './sceneCast'
import { PERSON_POSES } from './scenePoses'
import type { DirectorViewQuery, ShotRevisionProposalSummary, WebMcpEnvelope } from './types'

type JsonSchema = Record<string, unknown>
type ToolExecution = (input: Record<string, unknown>, context: { signal?: AbortSignal }) => Promise<WebMcpEnvelope>
type BrowserTool = { name: string; title: string; description: string; inputSchema: JsonSchema; annotations: Record<string, boolean>; execute: ToolExecution }
type ModelContext = { registerTool: (tool: BrowserTool, options: { signal: AbortSignal }) => void }

declare global { interface Document { modelContext?: ModelContext } }

const emptySchema = { type: 'object', properties: {}, required: [], additionalProperties: false } as const
const noSubjectOpen: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'no_subject_open',
  message: 'Open a shot, scene, or library asset, then read the director context again.', retryable: true,
}
const noSceneOpen: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'no_scene_open',
  message: 'No scene is open in the workspace. Ask the artist to open one, then read the context again.', retryable: true,
}
const noReferenceSelected: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'no_reference_selected',
  message: 'No reference is selected in the scene workspace. Ask the artist to choose one, then read the context again.', retryable: true,
}
const unsavedScene: WebMcpEnvelope = {
  ok: false, status: 'conflict', code: 'unsaved_scene',
  message: 'This scene has unsaved camera or object changes. Save or reopen it before asking an agent to read or propose against it.', retryable: true,
}
const comparisonView: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'comparison_view',
  message: 'Two image revisions are on screen. Switch to Single view before reading one revision for direction.', retryable: true,
}
const wrongSurface: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'wrong_surface',
  message: 'That tool applies to a different workspace than the one the artist has open. Read the director context again.', retryable: true,
}
const noActorSelected: WebMcpEnvelope = {
  ok: false, status: 'error', code: 'no_actor_selected',
  message: "No actor's Performance panel is open. Ask the artist to select an actor with a saved clip, then read the performance context again.", retryable: true,
}
const unsavedPerformance: WebMcpEnvelope = {
  ok: false, status: 'conflict', code: 'unsaved_performance',
  message: "The artist has unsaved changes in this actor's Performance panel. They save, propose or discard them first; then read the performance context again.", retryable: true,
}
const shotIdSchema = {
  type: 'object', properties: { shotId: { type: 'string', format: 'uuid', maxLength: 36 } }, required: ['shotId'], additionalProperties: false,
} as const

export const FRAMEWRIGHT_WEBMCP_TOOL_NAMES = [
  'get_storyboard_context', 'list_storyboard_shots', 'get_shot_details',
  'inspect_shot_continuity', 'get_director_context', 'search_scene_assets', 'search_project_images', 'observe_current_frame',
  'propose_shot_revision', 'propose_scene_edit', 'propose_scene_blockout', 'get_generation_status',
  'get_performance_context', 'propose_performance_change',
] as const

export interface WebMcpBridgeOptions {
  getSelectedShotId: () => string | undefined
  getSelectedShotVersion: () => number | undefined
  /** What the artist actually has on screen, including an archived preview. */
  getDirectorView: () => DirectorViewQuery | undefined
  onAvailability: (available: boolean, detail: string) => void
  onActivity: (tool: string, state: 'Running' | 'Succeeded' | 'Failed' | 'Cancelled', message: string) => void
  onInspectShot: (shotId: string, continuity: boolean) => void
  onProposal: (proposal?: ShotRevisionProposalSummary) => void
  /** A scene proposal landed; the open scene should show it. */
  onSceneProposal: () => void
  /** A blockout plan landed; the open scene workspace should show it for review. */
  onSceneBlockout: () => void
  /** A performance proposal landed; the selected actor's Performance panel should list it. */
  onPerformanceProposal: () => void
  onJobStatus: (jobId: string) => void
}

let activeController: AbortController | undefined

export function registerFramewrightWebMcp(options: WebMcpBridgeOptions): () => void {
  activeController?.abort()
  const controller = new AbortController()
  activeController = controller
  const modelContext = document.modelContext
  if (typeof modelContext?.registerTool !== 'function') {
    options.onAvailability(false, 'This browser does not expose WebMCP. Framewright remains fully usable.')
    return () => controller.abort()
  }

  const read = { readOnlyHint: true, untrustedContentHint: true, consequentialHint: false }
  const run = (name: string, work: (input: Record<string, unknown>, signal?: AbortSignal) => Promise<WebMcpEnvelope>): ToolExecution => async (input, context) => {
    options.onActivity(name, 'Running', 'Agent request received.')
    try {
      const result = await work(input, context.signal)
      options.onActivity(name, result.ok ? 'Succeeded' : 'Failed', result.message)
      return result
    } catch (error) {
      const cancelled = error instanceof DOMException && error.name === 'AbortError'
      const message = cancelled ? 'Request cancelled.' : 'The browser request could not be completed.'
      options.onActivity(name, cancelled ? 'Cancelled' : 'Failed', message)
      return { ok: false, status: cancelled ? 'cancelled' : 'error', code: cancelled ? 'cancelled' : 'browser_request_failed', message, retryable: !cancelled }
    }
  }

  const tools: BrowserTool[] = [
    {
      name: 'get_storyboard_context', title: 'Get storyboard context',
      description: 'Read the active Framewright project and currently selected shot summary.', inputSchema: emptySchema, annotations: read,
      execute: run('get_storyboard_context', (_input, signal) => studioApi.webMcpContext(options.getSelectedShotId(), signal)),
    },
    {
      name: 'list_storyboard_shots', title: 'List storyboard shots',
      description: 'List a bounded page of shots in the active Framewright project.',
      inputSchema: { type: 'object', properties: { offset: { type: 'integer', minimum: 0, maximum: 10000 }, limit: { type: 'integer', minimum: 1, maximum: 20 } }, required: [], additionalProperties: false }, annotations: read,
      execute: run('list_storyboard_shots', (input, signal) => studioApi.webMcpShots(Number(input.offset ?? 0), Number(input.limit ?? 10), signal)),
    },
    {
      name: 'get_shot_details', title: 'Get shot details',
      description: 'Read one active-project shot, its authorities, notes, revision, and media state.', inputSchema: shotIdSchema, annotations: read,
      execute: run('get_shot_details', async (input, signal) => { const id = String(input.shotId); const result = await studioApi.webMcpShot(id, signal); if (result.ok) options.onInspectShot(id, false); return result }),
    },
    {
      name: 'inspect_shot_continuity', title: 'Inspect shot continuity',
      description: 'Evaluate continuity for one active-project shot and open its review surface.', inputSchema: shotIdSchema, annotations: read,
      execute: run('inspect_shot_continuity', async (input, signal) => { const id = String(input.shotId); const result = await studioApi.webMcpContinuity(id, signal); if (result.ok) options.onInspectShot(id, true); return result }),
    },
    {
      name: 'get_director_context', title: 'Get director context',
      description: 'Read the exact saved shot, scene, or library asset state on screen and a token that binds later proposals to it. Unsaved scene drafts are refused rather than described as older state.',
      inputSchema: emptySchema, annotations: read,
      execute: run('get_director_context', (_input, signal) => {
        const view = options.getDirectorView()
        if (!view) return Promise.resolve(noSubjectOpen)
        // One tool, several surfaces: the packet describes whichever the artist has
        // open, so an agent never has to guess which workspace it is looking at.
        if (view.kind === 'asset') return view.comparing ? Promise.resolve(comparisonView) : studioApi.webMcpAssetContext(view, signal)
        if (view.kind === 'scene' && view.dirty) return Promise.resolve(unsavedScene)
        return view.kind === 'scene'
          ? studioApi.webMcpSceneContext(view.sceneId, view.instanceId, view.referenceAssetId, view.directorMode ?? false, view.time, signal)
          : studioApi.webMcpDirectorContext(view, signal)
      }),
    },
    {
      name: 'search_scene_assets', title: 'Search reusable scene assets',
      description: 'Search current, non-archived model revisions in the active project before proposing generation. Returned asset ids may be used as matchAssetId in a scene blockout proposal. This places and generates nothing.',
      inputSchema: {
        type: 'object', properties: {
          search: { type: 'string', maxLength: 120 },
          offset: { type: 'integer', minimum: 0, maximum: 10000 },
          limit: { type: 'integer', minimum: 1, maximum: 20 },
        }, required: [], additionalProperties: false,
      }, annotations: read,
      execute: run('search_scene_assets', (input, signal) => studioApi.webMcpSceneAssets(
        String(input.search ?? ''), Number(input.offset ?? 0), Number(input.limit ?? 10), signal)),
    },
    {
      name: 'search_project_images', title: 'Search project images',
      description: 'Search current, non-archived images in the active project, with their size and content hash. A returned assetId may be used as imageAssetId on a Card in a scene blockout proposal. This places, imports, and generates nothing.',
      inputSchema: {
        type: 'object', properties: {
          search: { type: 'string', maxLength: 120 },
          offset: { type: 'integer', minimum: 0, maximum: 10000 },
          limit: { type: 'integer', minimum: 1, maximum: 20 },
        }, required: [], additionalProperties: false,
      }, annotations: read,
      execute: run('search_project_images', (input, signal) => studioApi.webMcpProjectImages(
        String(input.search ?? ''), Number(input.offset ?? 0), Number(input.limit ?? 10), signal)),
    },
    {
      name: 'observe_current_frame', title: 'Observe the current frame',
      description: 'Resolve the picture for a previously read director context. A view that changed since then is refused so structured and visual context can never disagree.',
      inputSchema: {
        type: 'object', properties: { stateToken: { type: 'string', minLength: 64, maxLength: 64 } }, required: ['stateToken'], additionalProperties: false,
      }, annotations: read,
      execute: run('observe_current_frame', (input, signal) => {
        const view = options.getDirectorView()
        if (!view) return Promise.resolve(noSubjectOpen)
        if (view.kind === 'asset') return view.comparing ? Promise.resolve(comparisonView) : studioApi.webMcpAssetObservation(view, String(input.stateToken), signal)
        if (view.kind !== 'shot') return Promise.resolve(wrongSurface)
        return studioApi.webMcpDirectorObservation(view, String(input.stateToken), signal)
      }),
    },
    {
      name: 'propose_shot_revision', title: 'Propose shot revision',
      description: 'Stage reversible creative direction for human review, bound to a director context you have read, naming the notes it targets and the constraints it preserves. It changes no shot and dispatches nothing.',
      inputSchema: {
        type: 'object', properties: {
          shotId: { type: 'string', format: 'uuid', maxLength: 36 }, expectedVersion: { type: 'integer', minimum: 1, maximum: 1000000 },
          creativeDirection: { type: 'string', minLength: 1, maxLength: 1000 }, rationale: { type: 'string', maxLength: 600 },
          desiredMediaType: { type: 'string', enum: ['image', 'video'] }, authorityIds: { type: 'array', maxItems: 12, items: { type: 'string', minLength: 1, maxLength: 100 } },
          noteIds: { type: 'array', maxItems: 20, items: { type: 'string', format: 'uuid', maxLength: 36 } },
          preservedConstraints: { type: 'array', maxItems: 20, items: { type: 'string', minLength: 1, maxLength: 400 } },
          observedStateToken: { type: 'string', minLength: 64, maxLength: 64 },
          idempotencyKey: { type: 'string', minLength: 1, maxLength: 128 },
        }, required: ['shotId', 'expectedVersion', 'creativeDirection', 'rationale', 'desiredMediaType', 'authorityIds', 'noteIds', 'preservedConstraints', 'observedStateToken', 'idempotencyKey'], additionalProperties: false,
      }, annotations: { readOnlyHint: false, untrustedContentHint: true, consequentialHint: false },
      execute: run('propose_shot_revision', async (input, signal) => {
        const result = await studioApi.webMcpPropose(input as Parameters<typeof studioApi.webMcpPropose>[0], signal)
        if (result.ok) options.onProposal(result.data)
        return result
      }),
    },
    {
      name: 'propose_scene_edit', title: 'Propose a scene edit',
      description: 'Stage a reversible change to one named scene object, bound to a scene director context you have read. It moves nothing until the artist applies it and saves.',
      inputSchema: {
        type: 'object', properties: {
          instanceId: { type: 'string', format: 'uuid', maxLength: 36 },
          expectedSceneVersion: { type: 'integer', minimum: 1, maximum: 1000000 },
          observedStateToken: { type: 'string', minLength: 64, maxLength: 64 },
          direction: { type: 'string', minLength: 1, maxLength: 1000 },
          rationale: { type: 'string', maxLength: 600 },
          position: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
          rotation: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
          scale: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
          idempotencyKey: { type: 'string', minLength: 1, maxLength: 128 },
        },
        required: ['instanceId', 'expectedSceneVersion', 'observedStateToken', 'direction', 'rationale', 'idempotencyKey'],
        additionalProperties: false,
      },
      annotations: { readOnlyHint: false, untrustedContentHint: true, consequentialHint: false },
      execute: run('propose_scene_edit', async (input, signal) => {
        const view = options.getDirectorView()
        if (!view) return noSceneOpen
        if (view.kind !== 'scene') return wrongSurface
        if (view.dirty) return unsavedScene
        const result = await studioApi.webMcpProposeSceneEdit({ ...input, sceneId: view.sceneId, observedSceneTime: view.time }, signal)
        if (result.ok) options.onSceneProposal()
        return result
      }),
    },
    {
      name: 'propose_scene_blockout', title: 'Propose a scene blockout',
      description: 'Read the reference the artist has selected and stage a construction plan for it: what objects the scene needs, which of them the library already has, what stands in for the rest, and what the reference does not show. A Person stand-in may hold a pose and may be cast: identityMode Exact character needs a characterReferenceId, and any person may wear a wardrobeReferenceId; both name authorities listed in castAuthorities by get_director_context. A Card shows a picture and must name an image in the active project by imageAssetId: the assetId of the selected reference in the director context, or one returned by search_project_images. It builds nothing until the artist approves it, and nothing here renders or generates.',
      inputSchema: {
        type: 'object', properties: {
          observedReferenceHash: { type: 'string', minLength: 1, maxLength: 128 },
          title: { type: 'string', minLength: 1, maxLength: 120 },
          summary: { type: 'string', minLength: 1, maxLength: 1000 },
          camera: {
            type: 'object', properties: {
              yaw: { type: 'number' }, pitch: { type: 'number' }, distance: { type: 'number' },
              target: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
              fieldOfView: { type: 'number' },
            },
            required: ['yaw', 'pitch', 'distance', 'target', 'fieldOfView'], additionalProperties: false,
          },
          assumptions: { type: 'array', maxItems: 10, items: { type: 'string', maxLength: 300 } },
          uncertainties: { type: 'array', maxItems: 10, items: { type: 'string', maxLength: 300 } },
          items: {
            type: 'array', minItems: 1, maxItems: 12,
            items: {
              type: 'object', properties: {
                role: { type: 'string', minLength: 1, maxLength: 80 },
                matchAssetId: { type: 'string', format: 'uuid', maxLength: 36 },
                shape: { type: 'string', enum: ['Box', 'Cylinder', 'Sphere', 'Plane', 'Person', 'Card'] },
                size: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
                // Only for a Person, and only for a Card: the service refuses either on any other shape.
                pose: { type: 'string', enum: [...PERSON_POSES] },
                imageAssetId: { type: 'string', format: 'uuid', maxLength: 36 },
                // Only for a Person: who it is and what it wears, checked by the rule the artist's own casting follows.
                identityMode: { type: 'string', enum: [...IDENTITY_MODES] },
                characterReferenceId: { type: 'string', minLength: 1, maxLength: 100 },
                wardrobeReferenceId: { type: 'string', minLength: 1, maxLength: 100 },
                position: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
                rotation: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
                scale: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
                motionIntent: { type: 'string', maxLength: 200 },
                confidence: { type: 'string', enum: ['Certain', 'Approximate', 'Occluded'] },
                note: { type: 'string', maxLength: 300 },
              },
              required: ['role'], additionalProperties: false,
            },
          },
          idempotencyKey: { type: 'string', minLength: 1, maxLength: 128 },
        },
        required: ['observedReferenceHash', 'title', 'summary', 'items', 'idempotencyKey'],
        additionalProperties: false,
      },
      annotations: { readOnlyHint: false, untrustedContentHint: true, consequentialHint: false },
      execute: run('propose_scene_blockout', async (input, signal) => {
        const view = options.getDirectorView()
        if (!view) return noSceneOpen
        if (view.kind !== 'scene') return wrongSurface
        // The plan is always about the reference the artist has selected, never
        // one the agent chose for itself.
        if (!view.referenceAssetId) return noReferenceSelected
        const result = await studioApi.webMcpProposeSceneBlockout({ ...input, referenceAssetId: view.referenceAssetId }, signal)
        if (result.ok) options.onSceneBlockout()
        return result
      }),
    },
    {
      name: 'get_generation_status', title: 'Get generation status',
      description: 'Read bounded status for a server-minted Framewright generation job.',
      inputSchema: { type: 'object', properties: { jobId: { type: 'string', format: 'uuid', maxLength: 36 } }, required: ['jobId'], additionalProperties: false }, annotations: read,
      execute: run('get_generation_status', async (input, signal) => { const id = String(input.jobId); const result = await studioApi.webMcpJob(id, signal); if (result.ok) options.onJobStatus(id); return result }),
    },
    {
      name: 'get_performance_context', title: 'Get performance context',
      description: "Read the selected actor's saved performance in the open scene: its revision, the state token a proposal must carry, every beat, contact and span, the locks, the camera and the frame range the artist chose in the Performance panel. Unsaved scene or performance edits are refused rather than described as older state.",
      inputSchema: emptySchema, annotations: read,
      execute: run('get_performance_context', (_input, signal) => {
        const view = options.getDirectorView()
        if (!view) return Promise.resolve(noSceneOpen)
        if (view.kind !== 'scene') return Promise.resolve(wrongSurface)
        if (view.dirty) return Promise.resolve(unsavedScene)
        if (!view.performance) return Promise.resolve(noActorSelected)
        if (view.performance.dirty) return Promise.resolve(unsavedPerformance)
        const { instanceId, rangeStart, rangeEnd } = view.performance
        return studioApi.webMcpPerformanceContext(view.sceneId, instanceId, rangeStart, rangeEnd, view.time, signal)
      }),
    },
    {
      name: 'propose_performance_change', title: 'Propose a performance change',
      description: "Stage a change to the selected actor's performance for the artist to review: beats and contacts only, by id, all inside the frame range the artist chose, bound to the revision and state token from get_performance_context. It cannot lock or unlock anything and writes no revision; the artist applies or rejects it in the Performance panel. Applying approves, renders and ships nothing.",
      inputSchema: {
        type: 'object', properties: {
          instanceId: { type: 'string', format: 'uuid', maxLength: 36 },
          expectedSceneVersion: { type: 'integer', minimum: 1, maximum: 1000000 },
          expectedRevision: { type: 'integer', minimum: 0, maximum: 1000000 },
          observedStateToken: { type: 'string', minLength: 64, maxLength: 64 },
          rationale: { type: 'string', maxLength: 600 },
          beats: {
            type: 'array', maxItems: 16, items: {
              type: 'object', properties: {
                id: { type: 'string', minLength: 1, maxLength: 64 }, name: { type: 'string', minLength: 1, maxLength: 60 },
                frame: { type: 'integer', minimum: 0, maximum: 100000 }, remove: { type: 'boolean' },
              }, required: ['id'], additionalProperties: false,
            },
          },
          contacts: {
            type: 'array', maxItems: 8, items: {
              type: 'object', properties: {
                id: { type: 'string', minLength: 1, maxLength: 64 },
                effector: { type: 'string', enum: ['RightHand', 'LeftHand', 'RightFoot', 'LeftFoot'] },
                propInstanceId: { type: 'string', format: 'uuid', maxLength: 36 },
                localTarget: { type: 'array', minItems: 3, maxItems: 3, items: { type: 'number' } },
                startFrame: { type: 'integer', minimum: 0, maximum: 100000 }, endFrame: { type: 'integer', minimum: 0, maximum: 100000 },
                toleranceMm: { type: 'number', minimum: 1, maximum: 100 }, remove: { type: 'boolean' },
              }, required: ['id'], additionalProperties: false,
            },
          },
          idempotencyKey: { type: 'string', minLength: 1, maxLength: 128 },
        },
        required: ['instanceId', 'expectedSceneVersion', 'expectedRevision', 'observedStateToken', 'rationale', 'idempotencyKey'],
        additionalProperties: false,
      },
      annotations: { readOnlyHint: false, untrustedContentHint: true, consequentialHint: false },
      execute: run('propose_performance_change', async (input, signal) => {
        const view = options.getDirectorView()
        if (!view) return noSceneOpen
        if (view.kind !== 'scene') return wrongSurface
        if (view.dirty) return unsavedScene
        if (!view.performance) return noActorSelected
        if (view.performance.dirty) return unsavedPerformance
        // The proposal is about the actor the artist has selected, never one the agent chose for itself.
        if (input.instanceId !== view.performance.instanceId) {
          return {
            ok: false, status: 'error', code: 'wrong_target', retryable: true,
            message: 'That actor is not the one selected in the Performance panel. Read the performance context again and propose for the selected actor.',
          }
        }
        // ...and about the revision on screen. The service checks the same against the newest revision.
        if (input.expectedRevision !== view.performance.revision || input.observedStateToken !== view.performance.payloadHash) {
          return {
            ok: false, status: 'conflict', code: 'stale_context', retryable: true,
            message: `The Performance panel shows revision ${view.performance.revision}, not the one that context was read at. Read the performance context again.`,
          }
        }
        const { rangeStart, rangeEnd } = view.performance
        const result = await studioApi.webMcpProposePerformanceChange({ ...input, sceneId: view.sceneId, rangeStart, rangeEnd, observedTime: view.time }, signal)
        if (result.ok) options.onPerformanceProposal()
        return result
      }),
    },
  ]

  try {
    for (const tool of tools) modelContext.registerTool(tool, { signal: controller.signal })
    options.onAvailability(true, `${tools.length} tools registered for this tab.`)
  } catch (error) {
    controller.abort()
    const name = error instanceof DOMException ? error.name : 'RegistrationError'
    options.onAvailability(false, `WebMCP registration was refused (${name}). The ordinary app is unaffected.`)
  }

  return () => { if (activeController === controller) activeController = undefined; controller.abort() }
}
