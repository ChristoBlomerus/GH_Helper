/* eslint-disable @typescript-eslint/no-require-imports, @typescript-eslint/explicit-function-return-type -- a plain Node script the app runs as the host, not bundled, so CommonJS is what it is */
// A stand-in for GhCoach.Host that speaks protocol v1 badly on purpose: valid lines around lines the app must log and ignore.
// Run as `node fakeHost.cjs ...` (the arguments the app adds are ignored). It stays up until its input is closed.
// It also answers an `ask` with the golden `advice` line of the protocol fixtures, under the id it was asked with. With `--plan` the answer
// says a party plan follows, and the golden `plan` line comes after it.
const { readFileSync } = require('node:fs')
const { join } = require('node:path')
const readline = require('node:readline')

const golden = (name) =>
  JSON.parse(
    readFileSync(join(__dirname, '..', '..', 'tests', 'fixtures', 'protocol', name), 'utf8')
  )
const advice = golden('advice.json')
const plan = golden('plan.json')
// The card faces of the classes in the golden advice (the real host sends them once, ahead of the state, when the party is known).
const catalogue = JSON.stringify(golden('catalogue.json'))
const planFollows = process.argv.includes('--plan')
// `--state <name>` sends that protocol fixture as the host's state once it has said hello (the fit test uses a party of four).
const stateName = process.argv.includes('--state')
  ? process.argv[process.argv.indexOf('--state') + 1]
  : null
/** How often the state goes out again when there is one (the real host: 250 ms). */
const STATE_REPEAT_MS = 250
/** Long enough for a test to see the answer waiting for its plan. */
const PLAN_DELAY_MS = 1500
const lines = [
  JSON.stringify({ v: 1, type: 'hello', host: 'fake', mode: 'live' }),
  'this is not json',
  JSON.stringify({ v: 1, type: 'pong' }), // known type, wrong shape (no id)
  JSON.stringify({ v: 1, type: 'from-the-future', anything: true }), // unknown type: ignored without a log line
  JSON.stringify({
    v: 1,
    type: 'status',
    journal: { file: 'fake.ndjson', lines: 3, badLines: 0, lagMs: 10 },
    rules: { state: 'loaded', issues: 0 },
    error: null
  })
]
for (const line of lines) process.stdout.write(`${line}\n`)
// Said once: the app keeps the latest catalogue and hands it to a page that loads after it, as it does the real host's.
process.stdout.write(`${catalogue}\n`)
// The real host publishes its state every 250 ms and its status every second, so a page that was not listening yet (the app's first
// start is the slowest) gets them a moment later. Said once, they are lost to a page that loads after them, so they are repeated the
// same way, with the state when there is one. The bad lines above are not repeated: specs count the lines the app dropped.
const status = lines[lines.length - 1]
const state = stateName === null ? null : JSON.stringify(golden(stateName))
const publish = () => process.stdout.write(state === null ? `${status}\n` : `${status}\n${state}\n`)
if (state !== null) publish()
setInterval(publish, STATE_REPEAT_MS).unref()
readline.createInterface({ input: process.stdin }).on('line', (line) => {
  let command
  try {
    command = JSON.parse(line)
  } catch {
    return
  }
  if (command.type === 'ask' && Number.isInteger(command.id)) {
    const answer = { ...advice, id: command.id, advice: { ...advice.advice, planFollows } }
    process.stdout.write(`${JSON.stringify(answer)}\n`)
    if (planFollows) {
      setTimeout(
        () => process.stdout.write(`${JSON.stringify({ ...plan, id: command.id })}\n`),
        PLAN_DELAY_MS
      )
    }
  }
})
process.stdin.on('end', () => process.exit(0))
