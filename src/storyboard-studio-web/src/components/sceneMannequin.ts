import { Box3, BoxGeometry, CapsuleGeometry, Group, Mesh, SphereGeometry, type BufferGeometry, type Material, type Object3D } from 'three'
import { PERSON_JOINTS, PERSON_MODEL_HEIGHT, presetTurns, resolveTurns, type JointTurns, type PersonJoint } from '../scenePoses.ts'

/**
 * A simple posable figure for blocking: capsules on a joint tree, posed from a
 * named preset, or from a turn at every joint, and scaled to the stand-in's
 * height. It is drawn, not saved; the scene stores the shape, height, pose
 * name, and any custom turns.
 *
 * Its origin sits at the middle of its height, like every other stand-in, and
 * whatever the pose its lowest point is half its height below that, so the
 * same resting height puts a standing, seated, or lying figure on the floor.
 * A preset is centred over the origin. A custom pose keeps the centre of the
 * preset it started from, so turning one limb does not slide the body.
 * PersonPose.Extents on the service measures the same way.
 */
export function buildMannequin(height: number, pose: string | null | undefined, material: Material, joints?: Partial<JointTurns> | null) {
  const part = (geometry: BufferGeometry, x: number, y: number, z = 0) => {
    const mesh = new Mesh(geometry, material)
    mesh.position.set(x, y, z)
    return mesh
  }
  const joint = (name: PersonJoint, x: number, y: number, ...children: (Mesh | Group)[]) => {
    const group = new Group()
    group.name = name
    group.userData.joint = name
    group.position.set(x, y, 0)
    group.add(...children)
    return group
  }

  // Proportions of a 1.75 m adult, measured from the pelvis.
  const arm = (side: 1 | -1) => joint(side === 1 ? 'leftShoulder' : 'rightShoulder', 0.19 * side, 0.48,
    part(new CapsuleGeometry(0.045, 0.21, 4, 10), 0, -0.15),
    joint(side === 1 ? 'leftElbow' : 'rightElbow', 0, -0.3,
      part(new CapsuleGeometry(0.04, 0.19, 4, 10), 0, -0.13),
      part(new SphereGeometry(0.048, 12, 8), 0, -0.29)))
  const leg = (side: 1 | -1) => joint(side === 1 ? 'leftHip' : 'rightHip', 0.09 * side, -0.05,
    part(new CapsuleGeometry(0.065, 0.32, 4, 12), 0, -0.22),
    joint(side === 1 ? 'leftKnee' : 'rightKnee', 0, -0.45,
      part(new CapsuleGeometry(0.05, 0.33, 4, 10), 0, -0.21),
      part(new BoxGeometry(0.09, 0.06, 0.24), 0, -0.44, 0.05)))

  const body = joint('body', 0, 0.95,
    part(new BoxGeometry(0.32, 0.16, 0.2), 0, 0),
    joint('spine', 0, 0.06,
      part(new CapsuleGeometry(0.15, 0.24, 4, 14), 0, 0.22),
      joint('neck', 0, 0.44,
        part(new CapsuleGeometry(0.045, 0.05, 4, 8), 0, 0.03),
        part(new SphereGeometry(0.11, 18, 12), 0, 0.17, 0.01)),
      arm(1), arm(-1)),
    leg(1), leg(-1))

  const figure = new Group()
  figure.add(body)
  const root = new Group()
  root.add(figure)
  poseMannequin(root, height, pose, joints)
  return root
}

/** The joint group of a built figure, for turning it in place. */
export function mannequinJoint(root: Object3D, joint: PersonJoint): Object3D | undefined {
  return root.getObjectByName(joint)
}

const applyTurns = (figure: Object3D, turns: JointTurns) => {
  for (const name of PERSON_JOINTS) {
    const group = figure.getObjectByName(name)
    if (group) group.rotation.set(turns[name][0], turns[name][1], turns[name][2])
  }
}

/**
 * Poses a figure built by buildMannequin where it stands: turns every joint,
 * scales it to the height, and rests it on the floor. Measured apart from
 * whatever transform the object carries in the scene.
 */
export function poseMannequin(root: Object3D, height: number, pose: string | null | undefined, joints?: Partial<JointTurns> | null) {
  const figure = root.children[0]
  if (!figure) return
  root.remove(figure)
  figure.position.set(0, 0, 0)
  figure.scale.setScalar(height / PERSON_MODEL_HEIGHT)
  applyTurns(figure, presetTurns(pose))
  figure.updateMatrixWorld(true)
  const preset = new Box3().setFromObject(figure)
  let bounds = preset
  if (joints) {
    applyTurns(figure, resolveTurns(pose, joints))
    figure.updateMatrixWorld(true)
    bounds = new Box3().setFromObject(figure)
  }
  // Rest the lowest point at -height/2, centred over the preset's middle.
  figure.position.set(
    -(preset.min.x + preset.max.x) / 2,
    -height / 2 - bounds.min.y,
    -(preset.min.z + preset.max.z) / 2)
  root.add(figure)
  root.updateMatrixWorld(true)
}
