// The view a New angle asks for, in the multiple-angles LoRA's own words.
// The server snaps and checks the same values; this module only keeps the
// control honest about what will be sent.

export type NewAngleTilt = 'Low' | 'Level' | 'High' | 'Top'
export type NewAngleZoom = 'Wide' | 'Medium' | 'Close'
export interface NewAngleView { rotate: number; tilt: NewAngleTilt; zoom: NewAngleZoom }

export const azimuths = [
  'front view', 'front-right quarter view', 'right side view', 'back-right quarter view',
  'back view', 'back-left quarter view', 'left side view', 'front-left quarter view',
] as const
export const tilts: { value: NewAngleTilt; label: string; words: string }[] = [
  { value: 'Low', label: 'Low', words: 'low-angle shot' },
  { value: 'Level', label: 'Level', words: 'eye-level shot' },
  { value: 'High', label: 'High', words: 'elevated shot' },
  { value: 'Top', label: 'Top', words: 'high-angle shot' },
]
export const zooms: { value: NewAngleZoom; label: string; words: string }[] = [
  { value: 'Wide', label: 'Wide', words: 'wide shot' },
  { value: 'Medium', label: 'Medium', words: 'medium shot' },
  { value: 'Close', label: 'Close', words: 'close-up' },
]

export const straightOn: NewAngleView = { rotate: 0, tilt: 'Level', zoom: 'Medium' }

/** Any number of degrees, to the nearest 45, within one turn. */
export function snapRotate(degrees: number): number {
  const snapped = Math.round(degrees / 45) * 45
  return ((snapped % 360) + 360) % 360
}

/** One 45-degree step around the subject; positive turns toward its right. */
export function turn(view: NewAngleView, steps: number): NewAngleView {
  return { ...view, rotate: snapRotate(view.rotate + steps * 45) }
}

export function describeView(view: NewAngleView): string {
  const azimuth = azimuths[snapRotate(view.rotate) / 45]
  const tilt = tilts.find(item => item.value === view.tilt)!.words
  const zoom = zooms.find(item => item.value === view.zoom)!.words
  return `${azimuth}, ${tilt}, ${zoom}`
}

/** Where a camera stop sits on the ring drawn around the subject, seen from
 * above with the subject facing the viewer: the front is nearest the bottom,
 * and the subject's right is on the viewer's left. */
export function ringPoint(rotate: number, radius: number): { x: number; y: number } {
  const radians = (snapRotate(rotate) * Math.PI) / 180
  return { x: -Math.sin(radians) * radius, y: Math.cos(radians) * radius }
}
