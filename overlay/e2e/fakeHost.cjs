/* eslint-disable @typescript-eslint/no-require-imports -- a plain Node script the app runs as the host, not bundled, so CommonJS is what it is */
// A stand-in for GhCoach.Host that speaks protocol v1 badly on purpose: valid lines around lines the app must log and ignore.
// Run as `node fakeHost.cjs ...` (the arguments the app adds are ignored). It stays up until its input is closed.
// It also answers an `ask` with the golden `advice` line of the protocol fixtures, under the id it was asked with.
const { readFileSync } = require('node:fs')
const { join } = require('node:path')
const readline = require('node:readline')

const advice = JSON.parse(
  readFileSync(join(__dirname, '..', '..', 'tests', 'fixtures', 'protocol', 'advice.json'), 'utf8')
)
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
readline.createInterface({ input: process.stdin }).on('line', (line) => {
  let command
  try {
    command = JSON.parse(line)
  } catch {
    return
  }
  if (command.type === 'ask' && Number.isInteger(command.id)) {
    process.stdout.write(`${JSON.stringify({ ...advice, id: command.id })}\n`)
  }
})
process.stdin.on('end', () => process.exit(0))
