import { mock, test } from 'node:test'
import assert from 'node:assert/strict'
import { watchGraphicsReset } from '../src/graphicsReset.ts'

/**
 * The browser gives a lost WebGL context back only to a page that prevents the
 * loss, and the view offers to reopen only when the context does not come back
 * in time. These are the events a real reset sends, on a plain event target.
 */

const loss = () => new Event('webglcontextlost', { cancelable: true })

function watched(wait = 3000) {
  const canvas = new EventTarget()
  const heard: string[] = []
  const stop = watchGraphicsReset(canvas, {
    lost: () => heard.push('lost'),
    stalled: () => heard.push('stalled'),
    restored: () => heard.push('restored'),
  }, wait)
  return { canvas, heard, stop }
}

test('a lost context is asked back, and a returned one is not offered for reopening', () => {
  mock.timers.enable({ apis: ['setTimeout'] })
  try {
    const { canvas, heard } = watched()
    const lost = loss()
    canvas.dispatchEvent(lost)
    assert.equal(lost.defaultPrevented, true, 'without preventing the loss the browser never restores the context')
    mock.timers.tick(2999)
    canvas.dispatchEvent(new Event('webglcontextrestored'))
    mock.timers.tick(10_000)
    assert.deepEqual(heard, ['lost', 'restored'])
  } finally {
    mock.timers.reset()
  }
})

test('a context that does not come back in time is reported once, and can still come back later', () => {
  mock.timers.enable({ apis: ['setTimeout'] })
  try {
    const { canvas, heard } = watched()
    canvas.dispatchEvent(loss())
    mock.timers.tick(2999)
    assert.deepEqual(heard, ['lost'])
    mock.timers.tick(1)
    assert.deepEqual(heard, ['lost', 'stalled'])
    mock.timers.tick(10_000)
    canvas.dispatchEvent(new Event('webglcontextrestored'))
    assert.deepEqual(heard, ['lost', 'stalled', 'restored'])
    // A second reset waits afresh.
    canvas.dispatchEvent(loss())
    mock.timers.tick(2999)
    assert.deepEqual(heard, ['lost', 'stalled', 'restored', 'lost'])
    mock.timers.tick(1)
    assert.deepEqual(heard, ['lost', 'stalled', 'restored', 'lost', 'stalled'])
  } finally {
    mock.timers.reset()
  }
})

test('a view that stopped listening neither prevents its own release nor hears a late timer', () => {
  mock.timers.enable({ apis: ['setTimeout'] })
  try {
    const { canvas, heard, stop } = watched()
    canvas.dispatchEvent(loss())
    stop()
    mock.timers.tick(10_000)
    // Closing the view loses its context on purpose; that loss is final.
    const release = loss()
    canvas.dispatchEvent(release)
    canvas.dispatchEvent(new Event('webglcontextrestored'))
    assert.equal(release.defaultPrevented, false)
    assert.deepEqual(heard, ['lost'])
  } finally {
    mock.timers.reset()
  }
})
