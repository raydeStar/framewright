/**
 * Pose presets for the 3D person stand-in. The names match the Sketch blocking
 * kit's 2D poses and the service's list (SceneService.SupportedPoses), so a
 * pose means the same thing everywhere.
 *
 * The figure faces +Z with its left side on +X, and limbs hang along -Y from
 * their joints. Each entry is an XYZ Euler turn in radians at that joint:
 * a negative X turn swings a limb forward, and a positive X turn at a knee
 * folds the shin back. Joints not listed stay at rest.
 */
export const PERSON_POSES = ['Neutral', 'Walking', 'Running', 'Seated', 'Kneeling', 'Pointing', 'Reaching', 'Conversation', 'Prone'] as const
export type PersonPose = typeof PERSON_POSES[number]

export type PersonJoint =
  | 'body' | 'spine' | 'neck'
  | 'leftShoulder' | 'leftElbow' | 'rightShoulder' | 'rightElbow'
  | 'leftHip' | 'leftKnee' | 'rightHip' | 'rightKnee'

export type PoseAngles = Partial<Record<PersonJoint, [number, number, number]>>

const QUARTER = Math.PI / 2

export const POSE_ANGLES: Record<PersonPose, PoseAngles> = {
  Neutral: { leftShoulder: [0, 0, 0.12], rightShoulder: [0, 0, -0.12], leftElbow: [-0.1, 0, 0], rightElbow: [-0.1, 0, 0] },
  Walking: {
    leftHip: [-0.4, 0, 0], leftKnee: [0.15, 0, 0], rightHip: [0.3, 0, 0], rightKnee: [0.35, 0, 0],
    rightShoulder: [-0.35, 0, -0.08], rightElbow: [-0.3, 0, 0], leftShoulder: [0.3, 0, 0.08], leftElbow: [-0.2, 0, 0],
  },
  Running: {
    spine: [0.2, 0, 0],
    leftHip: [-0.9, 0, 0], leftKnee: [0.5, 0, 0], rightHip: [0.5, 0, 0], rightKnee: [1.3, 0, 0],
    rightShoulder: [-0.7, 0, -0.1], rightElbow: [-1.4, 0, 0], leftShoulder: [0.6, 0, 0.1], leftElbow: [-1.2, 0, 0],
  },
  Seated: {
    leftHip: [-QUARTER, 0, 0.05], rightHip: [-QUARTER, 0, -0.05], leftKnee: [QUARTER, 0, 0], rightKnee: [QUARTER, 0, 0],
    leftShoulder: [-0.25, 0, 0.1], rightShoulder: [-0.25, 0, -0.1], leftElbow: [-0.9, 0, 0], rightElbow: [-0.9, 0, 0],
  },
  Kneeling: {
    spine: [0.05, 0, 0],
    leftHip: [-1.4, 0, 0], leftKnee: [1.45, 0, 0], rightHip: [0.1, 0, 0], rightKnee: [QUARTER, 0, 0],
    leftShoulder: [0, 0, 0.12], rightShoulder: [0, 0, -0.12],
  },
  Pointing: { rightShoulder: [-1.5, 0, 0], leftShoulder: [0, 0, 0.12], neck: [0, -0.15, 0] },
  Reaching: { spine: [-0.05, 0, 0], rightShoulder: [-2.9, 0, -0.1], leftShoulder: [0, 0, 0.12] },
  Conversation: {
    neck: [0, 0.2, 0],
    rightShoulder: [-0.35, 0, -0.15], rightElbow: [-1.3, 0, 0], leftShoulder: [-0.15, 0, 0.12], leftElbow: [-0.6, 0, 0],
  },
  // Face down with the arms stretched past the head.
  Prone: { body: [QUARTER, 0, 0], leftShoulder: [-2.9, 0, 0.15], rightShoulder: [-2.9, 0, -0.15] },
}

/** A pose the studio knows, or Neutral for anything else (an older or hand-edited value). */
export function poseAngles(pose: string | null | undefined): PoseAngles {
  return (PERSON_POSES as readonly string[]).includes(pose ?? '') ? POSE_ANGLES[pose as PersonPose] : POSE_ANGLES.Neutral
}

/** The height the figure is modelled at; a stand-in's height scales it uniformly. */
export const PERSON_MODEL_HEIGHT = 1.75

/** Every joint, in the order a custom pose is stored (PersonPose.Joints on the service). */
export const PERSON_JOINTS: readonly PersonJoint[] = [
  'body', 'spine', 'neck', 'leftShoulder', 'leftElbow', 'rightShoulder', 'rightElbow', 'leftHip', 'leftKnee', 'rightHip', 'rightKnee',
]

/** A turn at every joint: a custom pose, or a preset written out in full. */
export type JointTurns = Record<PersonJoint, [number, number, number]>

/** What the artist sees each joint called. */
export const JOINT_LABELS: Record<PersonJoint, string> = {
  body: 'Whole body', spine: 'Torso', neck: 'Head',
  leftShoulder: 'Left shoulder', leftElbow: 'Left elbow', rightShoulder: 'Right shoulder', rightElbow: 'Right elbow',
  leftHip: 'Left hip', leftKnee: 'Left knee', rightHip: 'Right hip', rightKnee: 'Right knee',
}

/** A turn smaller than this from the nearest preset leaves that joint unchanged in words (about six degrees). */
export const CHANGED_TURN = 0.1

/**
 * How much more the whole body's lean counts than any one limb when finding the
 * nearest preset, so standing or lying is settled first: a standing figure with
 * an arm overhead is not "close to prone". PersonPose.BodyWeight on the service.
 */
export const BODY_WEIGHT = 10

/** A preset written out at every joint, rest where it lists none. */
export function presetTurns(pose: string | null | undefined): JointTurns {
  const angles = poseAngles(pose)
  return Object.fromEntries(PERSON_JOINTS.map(joint => [joint, [...(angles[joint] ?? [0, 0, 0])]])) as JointTurns
}

/** What the figure is drawn with: its custom turns when it has them, else its preset's. */
export function resolveTurns(pose: string | null | undefined, joints?: Partial<JointTurns> | null): JointTurns {
  if (!joints) return presetTurns(pose)
  const preset = presetTurns(pose)
  return Object.fromEntries(PERSON_JOINTS.map(joint => [joint, [...(joints[joint] ?? preset[joint])]])) as JointTurns
}

const wrap = (angle: number) => angle - 2 * Math.PI * Math.round(angle / (2 * Math.PI))

const LIMBS: [string, PersonJoint[]][] = [
  ['whole body', ['body']], ['torso', ['spine']], ['head', ['neck']],
  ['left arm', ['leftShoulder', 'leftElbow']], ['right arm', ['rightShoulder', 'rightElbow']],
  ['left leg', ['leftHip', 'leftKnee']], ['right leg', ['rightHip', 'rightKnee']],
]

/** The preset a custom pose is closest to, and the limbs that differ from it, whole body first and legs last. */
export function describeCustomPose(joints: JointTurns): { preset: PersonPose; changed: string[] } {
  let preset: PersonPose = PERSON_POSES[0]
  let best = Infinity
  for (const candidate of PERSON_POSES) {
    const turns = presetTurns(candidate)
    const distance = PERSON_JOINTS.reduce((sum, joint) => sum + (joint === 'body' ? BODY_WEIGHT : 1)
      * joints[joint].reduce((inner, value, axis) => inner + wrap(value - turns[joint][axis]) ** 2, 0), 0)
    if (distance < best) { best = distance; preset = candidate }
  }
  const turns = presetTurns(preset)
  const moved = new Set(PERSON_JOINTS.filter(joint => joints[joint].some((value, axis) => Math.abs(wrap(value - turns[joint][axis])) > CHANGED_TURN)))
  return { preset, changed: LIMBS.filter(([, members]) => members.some(joint => moved.has(joint))).map(([limb]) => limb) }
}

const joinWords = (words: string[]) => words.length === 1 ? words[0] : `${words.slice(0, -1).join(', ')} and ${words[words.length - 1]}`

/** "pointing pose", or "custom pose close to pointing, with the left arm moved". */
export function poseWords(pose: string | null | undefined, joints?: Partial<JointTurns> | null): string {
  if (!joints) return `${((PERSON_POSES as readonly string[]).includes(pose ?? '') ? pose! : 'Neutral').toLowerCase()} pose`
  const { preset, changed } = describeCustomPose(resolveTurns(pose, joints))
  return changed.length ? `custom pose close to ${preset.toLowerCase()}, with the ${joinWords(changed)} moved` : `${preset.toLowerCase()} pose`
}

/**
 * The turns after setting one joint, rounded as the service stores them, or
 * null when every joint is back at the preset, so the pose is a name again.
 */
export function turnJoint(pose: string | null | undefined, joints: Partial<JointTurns> | null | undefined, joint: PersonJoint, turn: [number, number, number]): JointTurns | null {
  const next = resolveTurns(pose, joints)
  next[joint] = turn.map(value => Math.round(wrap(value) * 10000) / 10000 + 0) as [number, number, number]
  const preset = presetTurns(pose)
  const same = PERSON_JOINTS.every(name => next[name].every((value, axis) => Math.abs(value - preset[name][axis]) < 1e-4))
  return same ? null : next
}
