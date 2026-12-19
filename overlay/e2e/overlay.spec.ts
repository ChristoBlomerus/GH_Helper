import { expect, test } from './fixtures'

test('the overlay window covers the primary display, is on top and can never take focus', async ({
  launch
}) => {
  const app = await launch()
  await app.firstWindow()

  const state = await app.evaluate(({ BrowserWindow, screen }) => {
    const window = BrowserWindow.getAllWindows()[0]
    return {
      visible: window.isVisible(),
      focusable: window.isFocusable(),
      alwaysOnTop: window.isAlwaysOnTop(),
      bounds: window.getBounds(),
      display: screen.getPrimaryDisplay().bounds
    }
  })

  expect(state.visible).toBe(true)
  expect(state.focusable).toBe(false)
  expect(state.alwaysOnTop).toBe(true)
  expect(state.bounds).toEqual(state.display)
})

test('the page starts in view mode: every tile, no handles, no edit bar and no toolbar', async ({
  launch
}) => {
  const page = await (await launch()).firstWindow()

  for (const id of [
    'board',
    'pace',
    'damage',
    'support',
    'deck',
    'threat',
    'win',
    'cards',
    'ask'
  ]) {
    await expect(page.getByTestId(`frame-${id}`)).toBeVisible()
  }
  await expect(page.locator('main')).toHaveClass(/overlay--view/)
  await expect(page.getByRole('complementary', { name: 'Edit layout' })).toHaveCount(0)
  await expect(page.getByRole('navigation', { name: 'Overlay pages' })).toHaveCount(0)
  await expect(page.getByTestId('frame-damage-handle')).toHaveCount(0)
})

test('the renderer is isolated: only the fixed calls exist, no Node, and a strict CSP', async ({
  launch
}) => {
  const page = await (await launch()).firstWindow()

  const probe = await page.evaluate(() => ({
    bridge: Object.keys(window.ghcoach ?? {}),
    require: typeof (window as unknown as Record<string, unknown>).require,
    process: typeof (window as unknown as Record<string, unknown>).process,
    csp: document
      .querySelector('meta[http-equiv="Content-Security-Policy"]')
      ?.getAttribute('content')
  }))

  expect([...probe.bridge].sort()).toEqual([
    'getCardSharing',
    'getCatalogue',
    'getDisplay',
    'getLayout',
    'onAsk',
    'onCardSharing',
    'onCatalogue',
    'onCommand',
    'onDisplay',
    'onMode',
    'onState',
    'onStatus',
    'saveLayout',
    'setCardSharing'
  ])
  expect(probe.require).toBe('undefined')
  expect(probe.process).toBe('undefined')
  expect(probe.csp).toContain("default-src 'none'")
  expect(probe.csp).not.toContain('unsafe-inline')
})

test('the page is refused every permission it asks about', async ({ launch }) => {
  const page = await (await launch()).firstWindow()

  const answers = await page.evaluate(async () => {
    const names = ['geolocation', 'notifications', 'camera', 'microphone'] as const
    return Promise.all(
      names.map(async (name) => {
        try {
          return (await navigator.permissions.query({ name: name as PermissionName })).state
        } catch {
          return 'unsupported'
        }
      })
    )
  })

  for (const answer of answers) expect(['denied', 'unsupported']).toContain(answer)
})
