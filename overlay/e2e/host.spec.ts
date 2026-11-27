import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect, hostPid, isAlive, test } from './fixtures'

const RESTART_BUDGET_MS = 2000

test('shows the round and phase from a replaying host', async ({ launch }) => {
  const page = await (await launch()).firstWindow()

  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  // The synthetic journal has six rounds and ends in the Action phase of the sixth.
  await expect(page.getByTestId('scenario-round')).toHaveText('Round 6', { timeout: 15_000 })
  await expect(page.getByTestId('scenario-phase')).toHaveText('Action')
  await expect(page.getByTestId('tile-damage')).toBeVisible()
})

test('a killed host shows "restarting" and is back within two seconds', async ({ launch }) => {
  const app = await launch()
  const page = await app.firstWindow()
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  const firstPid = await hostPid(app)
  expect(firstPid).toBeGreaterThan(0)

  const killedAt = Date.now()
  process.kill(firstPid as number)

  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'restarting')
  await expect(page.getByTestId('host-state')).toContainText('Host restarting')
  await expect
    .poll(async () => hostPid(app), { timeout: RESTART_BUDGET_MS, intervals: [50] })
    .not.toBe(firstPid)
  expect(Date.now() - killedAt).toBeLessThan(RESTART_BUDGET_MS)
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  // The new host sends its tiles again.
  await expect(page.getByTestId('scenario-round')).toHaveText('Round 6', { timeout: 15_000 })
})

test('no host process is left after the app quits', async ({ launch }) => {
  const app = await launch()
  const page = await app.firstWindow()
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  const pid = (await hostPid(app)) as number
  expect(isAlive(pid)).toBe(true)

  await app.close()

  await expect.poll(() => isAlive(pid), { timeout: 5000 }).toBe(false)
})

test('an invalid host line is logged and ignored, and the valid ones around it still arrive', async ({
  launch,
  userData
}) => {
  const fakeHost = join(__dirname, 'fakeHost.cjs')
  const app = await launch({ hostPath: process.execPath, hostArgs: `"${fakeHost}"` })
  const page = await app.firstWindow()

  await expect(page.getByTestId('host-state')).toContainText('fake.ndjson · 3 lines')
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')

  const logPath = join(userData, 'logs', 'host.log')
  await expect
    .poll(() => {
      try {
        return readFileSync(logPath, 'utf8')
      } catch {
        return ''
      }
    })
    .toContain('Dropped an invalid line from the host: not JSON')
  const log = readFileSync(logPath, 'utf8')
  expect(log).toContain('pong')
  expect(log).not.toContain('from-the-future') // an unknown type is ignored silently, as the protocol asks
})
