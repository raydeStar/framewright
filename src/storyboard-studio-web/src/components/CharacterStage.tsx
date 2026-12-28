import { useEffect, useRef, useState } from 'react'
import { AmbientLight, Box3, BufferAttribute, BufferGeometry, Color, DirectionalLight, GridHelper, LineBasicMaterial, LineSegments, Mesh, MeshStandardMaterial, PerspectiveCamera, Plane, PMREMGenerator, Raycaster, Scene, SRGBColorSpace, Vector2, Vector3, WebGLRenderer, type Material, type Object3D, type Quaternion } from 'three'
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js'
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js'
import { Pause, Play, SkipBack } from 'lucide-react'
import { PART_WORDS, sampleTrack, seconds } from '../characterMotion'
import { watchGraphicsReset, type GraphicsState } from '../graphicsReset'
import type { CharacterDetail, CharacterMotionFrames, CharacterNodeTrack, CharacterPart, Triple } from '../types'
import GraphicsResetNotice from './GraphicsResetNotice'
import { sharpenTextures } from './textureQuality'

export type StageView = 'front' | 'left' | 'right' | 'back' | 'three-quarter' | 'top'

interface Props {
  character: CharacterDetail
  /** The motion being watched or made, worked out frame by frame by the service. */
  motion?: CharacterMotionFrames
  /** One pose shown in place of the motion while it is being changed. Playing puts the motion back. */
  still?: CharacterNodeTrack[]
  /** Hands, feet and hips can be dragged. */
  editing: boolean
  clay: boolean
  bones: boolean
  /** Look from a side; a new object each time it is asked. */
  view: { from: StageView }
  /** Go to a moment, playing or paused; a new object each time it is asked. */
  go: { time: number; play: boolean }
  /** Moments that have a key pose, marked under the scrubber. */
  keys?: number[]
  /** Where the motion was stopped or scrubbed to. */
  onRest: (time: number) => void
  onPlay: () => void
  /** A part dragged to a place in the scene, in metres. */
  onDrag: (part: CharacterPart, to: Triple) => void
}

interface Surface {
  draw: () => void; pose: () => void; play: (on: boolean) => void; seek: (time: number) => void; look: (from: StageView) => void; dress: () => void
  grab: (part: CharacterPart, x: number, y: number) => ((x: number, y: number) => Triple | undefined) | undefined
  nudge: (part: CharacterPart, right: number, up: number, near: number) => Triple | undefined
}

/**
 * One character, moved only by what the service worked out.
 *
 * The page never solves a pose itself. It asks, and lays the answer onto the
 * file's own nodes, so what an artist sees here is what an assistant measured
 * and what a scene will play. The model's file is never changed.
 */
export default function CharacterStage(props: Props) {
  const { character, motion, still, editing, clay, bones, view, go, keys, onRest, onPlay, onDrag } = props
  const host = useRef<HTMLDivElement>(null)
  const grips = useRef(new Map<CharacterPart, HTMLButtonElement>())
  const surface = useRef<Surface | undefined>(undefined)
  const [state, setState] = useState<'loading' | 'ready' | 'failed' | 'unsupported'>('loading')
  const [graphics, setGraphics] = useState<GraphicsState>('live')
  const [attempt, setAttempt] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [time, setTime] = useState(0)
  const [speed, setSpeed] = useState(1)
  // The surface reads these as it draws; changing one must not rebuild it.
  const now = useRef({ motion, still, clay, bones, speed, time: 0, playing: false, onRest })
  now.current = { ...now.current, motion, still, clay, bones, speed, onRest }

  const { contentUrl, handles, lines, forward } = character
  useEffect(() => {
    const container = host.current
    if (!container) return
    let renderer: WebGLRenderer
    try { renderer = new WebGLRenderer({ antialias: true, alpha: true }) } catch { setState('unsupported'); return }
    let disposed = false
    setState('loading'); setGraphics('live')
    // The model's own height, known once it is loaded: one with no skeleton yet has no other measurement.
    let height = 1.7
    const scene = new Scene()
    const camera = new PerspectiveCamera(32, 1, height * 0.01, height * 60)
    renderer.outputColorSpace = SRGBColorSpace
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2))
    renderer.domElement.setAttribute('aria-hidden', 'true')
    container.appendChild(renderer.domElement)
    const furnish = () => {
      const generator = new PMREMGenerator(renderer)
      scene.environment = generator.fromScene(new RoomEnvironment(), 0.04).texture
      generator.dispose()
    }
    furnish()
    scene.environmentIntensity = 0.55
    const key = new DirectionalLight(0xffffff, 1.7)
    key.position.set(1, 2, 1.6)
    scene.add(new AmbientLight(0xffffff, 0.35), key)
    const grid = new GridHelper(5, 20, new Color('#4b5c55'), new Color('#26302c'))
    scene.add(grid)

    const nodes = new Map<number, Object3D>()
    const rest = new Map<Object3D, { position: Vector3; quaternion: Quaternion; scale: Vector3 }>()
    const dressed: { mesh: Mesh; own: Material | Material[]; plain: Material }[] = []
    const lineGeometry = new BufferGeometry()
    lineGeometry.setAttribute('position', new BufferAttribute(new Float32Array(lines.length * 6), 3))
    const skeleton = new LineSegments(lineGeometry, new LineBasicMaterial({ color: 0xffd84d, depthTest: false, transparent: true }))
    skeleton.renderOrder = 10
    skeleton.frustumCulled = false
    scene.add(skeleton)
    const point = new Vector3()

    const draw = () => {
      if (disposed) return
      scene.updateMatrixWorld()
      skeleton.visible = now.current.bones
      if (skeleton.visible) {
        const places = lineGeometry.getAttribute('position') as BufferAttribute
        lines.forEach(([node, parent], index) => {
          for (const [end, id] of [node, parent].entries()) {
            nodes.get(id)?.getWorldPosition(point)
            places.setXYZ(index * 2 + end, point.x, point.y, point.z)
          }
        })
        places.needsUpdate = true
      }
      renderer.render(scene, camera)
      // How much of the view's height the standing character fills, for anything checking that it is in frame.
      container.dataset.fills = (height / (2 * camera.position.distanceTo(controls.target) * Math.tan(camera.fov * Math.PI / 360))).toFixed(2)
      // Grips are ordinary buttons laid over the picture, so a finger, a pen and a keyboard can all reach them.
      for (const { part, node } of handles) {
        const grip = grips.current.get(part)
        const object = nodes.get(node)
        if (!object) continue
        object.getWorldPosition(point)
        container.dataset[part] = point.toArray().map(value => value.toFixed(3)).join(',')
        if (!grip) continue
        point.project(camera)
        grip.style.transform = `translate(${((point.x + 1) / 2 * container.clientWidth).toFixed(1)}px, ${((1 - point.y) / 2 * container.clientHeight).toFixed(1)}px)`
      }
    }

    const lay = (tracks: CharacterNodeTrack[], count: number, rate: number, at: number) => {
      for (const [object, own] of rest) { object.position.copy(own.position); object.quaternion.copy(own.quaternion); object.scale.copy(own.scale) }
      for (const track of tracks) {
        const object = nodes.get(track.node)
        if (!object) continue
        const placed = sampleTrack(track, count, rate, at)
        object.quaternion.set(...placed.rotation)
        if (placed.translation) object.position.set(...placed.translation)
        if (placed.scale) object.scale.set(...placed.scale)
      }
    }
    const pose = () => {
      const { motion, still, playing, time } = now.current
      if (still && !playing) lay(still, 1, 30, 0)
      else if (motion) lay(motion.tracks, motion.frameCount, motion.framesPerSecond, time)
      else lay([], 1, 30, 0)
      container.dataset.time = time.toFixed(3)
      draw()
    }

    let ticking = 0
    let before = 0
    const set = (at: number) => { now.current.time = at; setTime(at) }
    const stop = () => { cancelAnimationFrame(ticking); now.current.playing = false; setPlaying(false) }
    const tick = (stamp: number) => {
      const { motion, speed, time } = now.current
      if (disposed || !motion) return
      const next = time + Math.min((stamp - before) / 1000, 0.1) * speed
      before = stamp
      if (next >= motion.duration && !motion.loop) {
        set(motion.duration); stop(); pose(); now.current.onRest(motion.duration)
        return
      }
      set(motion.duration > 0 ? next % motion.duration : 0)
      pose()
      ticking = requestAnimationFrame(tick)
    }
    const play = (on: boolean) => {
      cancelAnimationFrame(ticking)
      const { motion, time } = now.current
      if (!on || !motion || motion.duration <= 0) { stop(); pose(); return }
      if (time >= motion.duration - 0.001) set(0)
      now.current.playing = true
      setPlaying(true)
      before = performance.now()
      ticking = requestAnimationFrame(tick)
    }
    const seek = (at: number) => { stop(); set(Math.min(Math.max(at, 0), now.current.motion?.duration ?? 0)); pose() }

    const controls = new OrbitControls(camera, renderer.domElement)
    controls.enableDamping = false
    controls.addEventListener('change', draw)
    let floor = 0
    const middle = new Vector3()
    const look = (from: StageView) => {
      const ahead = new Vector3(...forward).setY(0).normalize()
      const left = new Vector3(0, 1, 0).cross(ahead)
      const towards = { front: ahead, back: ahead.clone().negate(), left, right: left.clone().negate(),
        top: new Vector3(0, 1, 0).addScaledVector(ahead, 0.001),
        'three-quarter': ahead.clone().addScaledVector(left, 0.7).setY(0.25) }[from].normalize()
      const half = Math.tan(camera.fov * Math.PI / 360)
      const distance = height * 0.62 / half * Math.max(1, 1.05 / camera.aspect)
      controls.target.set(middle.x, floor + height * 0.5, middle.z)
      camera.position.copy(controls.target).addScaledVector(towards, distance)
      controls.update()
      draw()
    }

    const dress = () => {
      for (const { mesh, own, plain } of dressed) mesh.material = now.current.clay ? plain : own
      draw()
    }
    const resize = () => {
      const [width, tall] = [Math.max(1, container.clientWidth), Math.max(1, container.clientHeight)]
      renderer.setSize(width, tall, false)
      camera.aspect = width / tall
      camera.updateProjectionMatrix()
      draw()
    }
    const observer = new ResizeObserver(resize)
    observer.observe(container)

    // A drag moves in the plane that faces the viewer through the part, so it follows the finger from any side.
    const ray = new Raycaster()
    const under = (x: number, y: number, plane: Plane) => {
      const box = container.getBoundingClientRect()
      ray.setFromCamera(new Vector2((x - box.left) / box.width * 2 - 1, 1 - (y - box.top) / box.height * 2), camera)
      return ray.ray.intersectPlane(plane, new Vector3()) ?? undefined
    }
    const placeOf = (part: CharacterPart) => {
      const object = nodes.get(handles.find(handle => handle.part === part)?.node ?? -1)
      return object?.getWorldPosition(new Vector3())
    }
    const grab: Surface['grab'] = (part, x, y) => {
      const start = placeOf(part)
      if (!start) return
      const plane = new Plane().setFromNormalAndCoplanarPoint(camera.getWorldDirection(new Vector3()), start)
      const offset = under(x, y, plane)?.sub(start) ?? new Vector3()
      return (toX, toY) => under(toX, toY, plane)?.sub(offset).toArray()
    }
    const nudge: Surface['nudge'] = (part, right, up, near) => placeOf(part)
      ?.addScaledVector(new Vector3().setFromMatrixColumn(camera.matrixWorld, 0), right * height)
      .addScaledVector(new Vector3().setFromMatrixColumn(camera.matrixWorld, 1), up * height)
      .addScaledVector(new Vector3().setFromMatrixColumn(camera.matrixWorld, 2), near * height).toArray()

    surface.current = { draw, pose, play, seek, look, dress, grab, nudge }
    const unwatch = watchGraphicsReset(renderer.domElement, {
      lost: () => { if (!disposed) setGraphics('lost') },
      stalled: () => { if (!disposed) setGraphics('stalled') },
      restored: () => { if (!disposed) { furnish(); setGraphics('live'); draw() } },
    })

    let loaded: Object3D | undefined
    new GLTFLoader().load(contentUrl, gltf => {
      if (disposed) { release(gltf.scene); return }
      loaded = gltf.scene
      loaded.traverse(object => {
        // The service names nodes by their place in the file; three.js renames them.
        const index = (gltf.parser.associations.get(object) as { nodes?: number } | undefined)?.nodes
        if (index !== undefined) nodes.set(index, object)
        rest.set(object, { position: object.position.clone(), quaternion: object.quaternion.clone(), scale: object.scale.clone() })
        if (!(object instanceof Mesh)) return
        // A bent arm leaves the box the file gave the resting body.
        object.frustumCulled = false
        const own = object.material as Material | Material[]
        dressed.push({ mesh: object, own, plain: new MeshStandardMaterial({ color: 0xc9c5bd, roughness: 0.82, metalness: 0, side: (Array.isArray(own) ? own[0] : own).side }) })
      })
      scene.add(loaded)
      const box = new Box3().setFromObject(loaded)
      height = Math.max(box.max.y - box.min.y, 0.01)
      floor = box.min.y
      box.getCenter(middle)
      camera.near = height * 0.01
      camera.far = height * 60
      controls.minDistance = height * 0.25
      controls.maxDistance = height * 12
      grid.position.y = floor
      grid.scale.setScalar(height)
      sharpenTextures(loaded, renderer)
      dress(); resize(); look('three-quarter'); pose()
      setState('ready')
      void renderer.compileAsync(scene, camera).then(() => { if (!disposed) draw() })
    }, undefined, () => { if (!disposed) setState('failed') })

    return () => {
      disposed = true
      cancelAnimationFrame(ticking)
      observer.disconnect()
      unwatch()
      controls.dispose()
      for (const { plain } of dressed) plain.dispose()
      if (loaded) release(loaded)
      lineGeometry.dispose()
      ;(skeleton.material as Material).dispose()
      grid.dispose()
      scene.environment?.dispose()
      renderer.dispose()
      renderer.forceContextLoss()
      renderer.domElement.remove()
      surface.current = undefined
    }
  }, [attempt, contentUrl, forward, handles, lines])

  const duration = motion?.duration ?? 0
  useEffect(() => {
    if (now.current.time > duration) { now.current.time = duration; setTime(duration) }
    surface.current?.pose()
  }, [motion, still, duration])
  useEffect(() => { surface.current?.dress() }, [clay])
  useEffect(() => { surface.current?.draw() }, [bones, editing])
  useEffect(() => { surface.current?.look(view.from) }, [view])
  // Asked for once, with the motion already in hand. A motion worked out again while it is being changed keeps its time.
  useEffect(() => {
    surface.current?.seek(go.time)
    if (go.play) surface.current?.play(true)
  }, [go])

  const holding = useRef<((x: number, y: number) => Triple | undefined) | undefined>(undefined)
  const togglePlay = () => {
    if (playing) { surface.current?.seek(now.current.time); onRest(now.current.time) }
    else { onPlay(); surface.current?.play(true) }
  }

  return <div className="animate-stage">
    <div ref={host} className="animate-canvas" data-testid="character-stage" data-state={state} role="group" aria-label={`3D view of ${character.name}. Drag to orbit, scroll or pinch to zoom.`}>
      {state !== 'ready' && <p className="animate-stage-note" role="status">{state === 'loading' ? 'Loading the character…'
        : state === 'unsupported' ? 'This browser cannot open a 3D view. The checks and pictures still work.'
        : 'This character could not be opened in the 3D view. Its file is unchanged.'}</p>}
      {editing && !playing && state === 'ready' && handles.map(({ part }) => <button key={part} type="button" className={`animate-grip ${part}`} data-testid={`grip-${part}`}
        ref={element => { if (element) grips.current.set(part, element); else grips.current.delete(part) }}
        aria-label={`${PART_WORDS[part]}. Drag, or use the arrow keys; Page Up and Page Down move it nearer and further.`} title={PART_WORDS[part]}
        onPointerDown={event => {
          if (event.button !== 0) return
          event.preventDefault()
          event.currentTarget.focus()
          event.currentTarget.setPointerCapture(event.pointerId)
          holding.current = surface.current?.grab(part, event.clientX, event.clientY)
        }}
        onPointerMove={event => { const to = holding.current?.(event.clientX, event.clientY); if (to) onDrag(part, to) }}
        onPointerUp={() => { holding.current = undefined }} onPointerCancel={() => { holding.current = undefined }}
        onKeyDown={event => {
          const step = event.shiftKey ? 0.05 : 0.01
          const move = ({ ArrowLeft: [-step, 0, 0], ArrowRight: [step, 0, 0], ArrowUp: [0, step, 0], ArrowDown: [0, -step, 0], PageUp: [0, 0, step], PageDown: [0, 0, -step] } as Record<string, Triple>)[event.key]
          if (!move) return
          event.preventDefault()
          const to = surface.current?.nudge(part, ...move)
          if (to) onDrag(part, to)
        }} />)}
      <GraphicsResetNotice state={graphics} onReopen={() => setAttempt(value => value + 1)} />
    </div>
    <div className="animate-transport">
      <button type="button" className="icon-button" aria-label="Back to the start" title="Back to the start" disabled={duration <= 0} onClick={() => { surface.current?.seek(0); onRest(0) }}><SkipBack size={17} /></button>
      <button type="button" className="primary animate-play" data-testid="character-play" disabled={duration <= 0 || state !== 'ready'} onClick={togglePlay}>{playing ? <Pause size={16} /> : <Play size={16} />}{playing ? 'Pause' : 'Play'}</button>
      <div className="animate-scrub">
        <input type="range" min={0} max={duration || 1} step={1 / 30} value={Math.min(time, duration)} disabled={duration <= 0} aria-label="Time" data-testid="character-time"
          aria-valuetext={seconds(time)} onChange={event => { const at = Number(event.target.value); surface.current?.seek(at); onRest(at) }} />
        {keys && duration > 0 && <div className="animate-keys">{keys.map((at, index) => <button key={at} type="button" aria-label={`Key ${index + 1} at ${seconds(at)}`} title={`Key ${index + 1} · ${seconds(at)}`}
          className={Math.abs(at - time) < 1 / 60 ? 'active' : ''} style={{ left: `${at / duration * 100}%` }} onClick={() => { surface.current?.seek(at); onRest(at) }} />)}</div>}
      </div>
      <output aria-live="off">{seconds(time)} / {seconds(duration)}</output>
      <select aria-label="Playback speed" value={speed} onChange={event => setSpeed(Number(event.target.value))}><option value={1}>1×</option><option value={0.5}>½×</option><option value={0.25}>¼×</option></select>
    </div>
  </div>
}

function release(root: Object3D) {
  root.traverse(object => {
    if (!(object instanceof Mesh)) return
    object.geometry.dispose()
    for (const material of Array.isArray(object.material) ? object.material : [object.material]) {
      for (const value of Object.values(material as Record<string, unknown>))
        if (value && typeof value === 'object' && 'isTexture' in value) (value as unknown as { dispose: () => void }).dispose()
      ;(material as Material).dispose()
    }
  })
}
