import { test } from 'node:test'
import assert from 'node:assert/strict'
import { addressChange, formatWorkspaceRoute, parseRoute, showRoute } from '../src/routes.ts'

const id = 'a1b2c3d4-0000-4000-8000-000000000001'
const other = 'a1b2c3d4-0000-4000-8000-000000000002'
const lantern = 'sky-lantern'
const lanternTwo = 'sky-lantern-2'

test('moving to another workspace, shot or reference is a step Back returns from', () => {
  assert.equal(addressChange('/', '/assets'), 'push')
  assert.equal(addressChange('/assets/images', '/scene'), 'push')
  assert.equal(addressChange('/scene', '/'), 'push')
  assert.equal(addressChange('/sounds', '/world'), 'push')
  assert.equal(addressChange(`/shot/${id}`, `/shot/${other}`), 'push')
  assert.equal(addressChange(`/shot/${id}`, `/review/${id}`), 'push')
  assert.equal(addressChange('/', `/shot/${id}`), 'push')
  assert.equal(addressChange('/', `/authority/${lantern}`), 'push')
  assert.equal(addressChange(`/authority/${lantern}`, `/authority/${lanternTwo}`), 'push')
  assert.equal(addressChange(`/authority/${lantern}`, '/'), 'push')
})

test('a view, filter, search or open asset inside the library refines the address in place', () => {
  assert.equal(addressChange('/assets', '/assets/images'), 'replace')
  assert.equal(addressChange('/assets/images', `/assets/images/${id}`), 'replace')
  assert.equal(addressChange(`/assets/images/${id}`, `/assets/images/${other}`), 'replace')
  assert.equal(addressChange('/assets/models', '/assets/models/review'), 'replace')
  assert.equal(addressChange('/assets?q=gear', '/assets?q=gear+pot&sort=name'), 'replace')
  assert.equal(addressChange(`/assets/collection/${id}`, '/assets/archived?review=Pending'), 'replace')
})

test('tidying the address the studio opened on adds no step', () => {
  assert.equal(addressChange('/', '/'), 'none')
  assert.equal(addressChange('/assets/images?q=gear', '/assets/images?q=gear'), 'none')
  assert.equal(addressChange('/somewhere/else', '/'), 'replace')
  assert.equal(addressChange('/?setup=1', '/'), 'replace')
  assert.equal(addressChange('/shot', '/'), 'replace')
  assert.equal(addressChange('/shot/not-an-id', '/'), 'replace')
  assert.equal(addressChange('/assets?review=Nonsense', '/assets'), 'replace')
})

test('a reference has an address of its own', () => {
  assert.deepEqual(parseRoute(`/authority/${lantern}`, ''), { workspace: 'authority', authorityId: lantern })
  assert.deepEqual(parseRoute(`/authority/${lanternTwo}`, ''), { workspace: 'authority', authorityId: lanternTwo })
  assert.deepEqual(parseRoute('/authority/authority-0123456789abcdef0123456789abcdef', '').authorityId, 'authority-0123456789abcdef0123456789abcdef')
  assert.deepEqual(parseRoute('/authority', ''), { workspace: 'board' })
  assert.deepEqual(parseRoute('/authority/sky%20lantern', ''), { workspace: 'board' })
  assert.deepEqual(parseRoute('/authority/..', ''), { workspace: 'board' })
  assert.equal(formatWorkspaceRoute('authority', undefined, lantern), `/authority/${lantern}`)
  assert.equal(formatWorkspaceRoute('authority', id), '/')
  assert.equal(formatWorkspaceRoute('board', id, lantern), '/')
  assert.equal(formatWorkspaceRoute('shot', id, lantern), `/shot/${id}`)
  const written = formatWorkspaceRoute('authority', undefined, lanternTwo)
  assert.deepEqual(parseRoute(written, ''), { workspace: 'authority', authorityId: lanternTwo })
})

test('the address is pushed for a new place and replaced for a refined one', () => {
  const calls: string[] = []
  const location = { pathname: '/', search: '' }
  const go = (url: string) => { const at = url.indexOf('?'); location.pathname = at < 0 ? url : url.slice(0, at); location.search = at < 0 ? '' : url.slice(at) }
  const history = {
    state: { kept: true },
    pushState: (_state: unknown, _title: string, url: string) => { calls.push(`push ${url}`); go(url) },
    replaceState: (state: unknown, _title: string, url: string) => { calls.push(`replace ${url} ${JSON.stringify(state)}`); go(url) },
  }
  const scope = globalThis as { window?: unknown }
  scope.window = { location, history }
  try {
    showRoute('/assets')
    showRoute('/assets/images')
    showRoute('/assets/images')
    showRoute(`/assets/images/${id}?q=gear`)
    showRoute('/scene')
    showRoute(`/shot/${id}`)
    showRoute(`/shot/${other}`)
  } finally { delete scope.window }
  assert.deepEqual(calls, [
    'push /assets',
    'replace /assets/images {"kept":true}',
    `replace /assets/images/${id}?q=gear {"kept":true}`,
    'push /scene',
    `push /shot/${id}`,
    `push /shot/${other}`,
  ])
})
