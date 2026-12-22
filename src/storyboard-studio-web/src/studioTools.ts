import {
  AudioLines, BadgeCheck, Blocks, Box, Boxes, Brush, Camera, Clapperboard, ClipboardCheck,
  FileVideo, Film, Globe2, Headphones, ImagePlus, Images, Mic2, Music2, Scissors, SlidersHorizontal, WandSparkles,
} from 'lucide-react'
import type { AssetSummary } from './types'

// One vocabulary for the board, the Create menu, and keyboard search.
// A new feature gets a discoverable home by joining its family here.
export const studioTools = [
  // The two things every project is made of come first; the rest are ways to feed them.
  { id: 'shot', group: 'Production', icon: Clapperboard, label: 'New shot', detail: 'Start with a sentence or a picture', terms: 'storyboard add' },
  { id: 'reference', group: 'Production', icon: BadgeCheck, label: 'New reference', detail: 'Keep a character, place or look consistent', terms: 'canon authority' },
  { id: 'image', group: 'Picture', icon: ImagePlus, label: 'New image', detail: 'Describe a still and choose references', terms: 'generate prompt concept art' },
  { id: 'draw', group: 'Picture', icon: Brush, label: 'Drawing pad', detail: 'Sketch on layers and save a PNG', terms: 'paint brush pencil canvas photoshop sketch', fresh: true },
  { id: 'video', group: 'Picture', icon: Film, label: 'Image to video', detail: 'Start a shot and direct its motion', terms: 'animate movie i2v', source: true, fresh: true },
  { id: 'model', group: 'Picture', icon: Box, label: 'Image to 3D', detail: 'Choose real size and model detail', terms: '3d mesh model rac compiler glb', source: true, fresh: true },
  { id: 'over', group: 'Picture', icon: WandSparkles, label: 'Draw over an image', detail: 'Use a picture as your underlay', terms: 'sketch paint annotate trace', source: true },
  { id: 'cut', group: 'Picture', icon: Scissors, label: 'Cut out a subject', detail: 'Remove a background into a revision', terms: 'mask transparent cutout', source: true },
  { id: 'angle', group: 'Picture', icon: Camera, label: 'Change the angle', detail: 'Set a new viewpoint from a picture', terms: 'camera new angle', source: true },
  { id: 'images', group: 'Picture', icon: Images, label: 'Image library', detail: 'Browse, import and compare revisions', terms: 'media assets photos upload' },
  { id: 'music', group: 'Sound', icon: Music2, label: 'Compose music', detail: 'Write a score, chords and lyrics', terms: 'yuE2 song abc' },
  { id: 'audio', group: 'Sound', icon: Headphones, label: 'Listen to takes', detail: 'Play audio, follow lyrics and mark cues', terms: 'music library song compare audio', fresh: true },
  { id: 'sounds', group: 'Sound', icon: AudioLines, label: 'Review effects', detail: 'Listen to imported sounds and keep the good ones', terms: 'sfx audio moss' },
  { id: 'voice', group: 'Sound', icon: Mic2, label: 'Voice profiles', detail: 'Manage voices for the sequence', terms: 'dialogue speech dubbing' },
  { id: 'scene', group: 'Production', icon: Boxes, label: 'Stage a scene', detail: 'Block out actors, props and cameras', terms: '3d director scene' },
  { id: 'videoLibrary', group: 'Production', icon: Film, label: 'Video library', detail: 'Browse clips and review renders', terms: 'playback' },
  { id: 'models', group: 'Production', icon: Blocks, label: 'Model library', detail: 'Inspect materials and prepare meshes', terms: '3d glb rig texture import' },
  { id: 'world', group: 'Production', icon: Globe2, label: 'World rules', detail: 'Set style and continuity across shots', terms: 'canon' },
  { id: 'quick', group: 'Production', icon: ClipboardCheck, label: 'Review assets', detail: 'Step through the project review queue', terms: 'quick review pending' },
  { id: 'export', group: 'Production', icon: FileVideo, label: 'Export film', detail: 'Check sequence delivery and sound', terms: 'render timeline movie' },
  { id: 'setup', group: 'Production', icon: SlidersHorizontal, label: 'Production setup', detail: 'Connect image generation and check storage', terms: 'settings integrations connect' },
] as const

export type StudioTool = typeof studioTools[number]
export type ToolId = StudioTool['id']
export type PictureTool = Extract<StudioTool, { source: true }>['id']
export type InspectorTool = Exclude<PictureTool, 'video' | 'over'>
export type OpenTool = (id: ToolId, image?: AssetSummary) => void

export function matchesTool(tool: StudioTool, query: string) {
  const haystack = [tool.group, tool.label, tool.detail, tool.terms].join(' ').toLowerCase()
  return query.toLowerCase().trim().split(/\s+/).every(word => haystack.includes(word))
}
