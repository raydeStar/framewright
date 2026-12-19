import type { Page } from '@playwright/test'

/**
 * Whether a page error is WebKit refusing a request because the page that
 * asked for it is being navigated away from.
 *
 * Once a navigation of the main frame has begun, WebKit refuses any request
 * the outgoing page starts, and reports each as a page error that reads
 * "Fetch API cannot load <url> due to access control checks." The request
 * never leaves the browser and the page that wanted it is being replaced. The
 * studio saves nothing as a page is left (no beforeunload, pagehide or
 * beacon), so what is refused is only a read the next page makes again. If
 * that ever changes, this must not hide it. A journey meets it by timing
 * alone: reloading while the library refreshes itself after a server event,
 * or while the page is still starting. Chromium says nothing in the same
 * case.
 *
 * Only exactly that is recognised: the refusal of a request to this server's
 * own API, raised after a navigation of the main frame has asked for its new
 * document and before that document has loaded. Every other error, and this
 * one at any other moment, is still an error.
 */
export function refusedByNavigation(page: Page) {
  let leaving = false
  page.on('request', request => {
    if (request.isNavigationRequest() && request.frame() === page.mainFrame()) leaving = true
  })
  page.on('domcontentloaded', () => { leaving = false })
  return (error: Error) => {
    if (!leaving) return false
    const refused = /^Fetch API cannot load (\S+) due to access control checks\.$/.exec(error.stack?.split('\n')[0] ?? '')
    if (!refused || !URL.canParse(refused[1]) || !URL.canParse(page.url())) return false
    const url = new URL(refused[1])
    return url.origin === new URL(page.url()).origin && url.pathname.startsWith('/api/')
  }
}
