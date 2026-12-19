/* eslint-disable @typescript-eslint/no-require-imports, @typescript-eslint/explicit-function-return-type -- a plain CommonJS script run by node */
// A stand-in for GhCoach.Host that sends one full, realistic snapshot, so the tiles can be photographed with every part filled in
// (the real host needs the game's rules export for the Deck tile). Used only by screenshots.spec.ts.
const state = JSON.parse(
  require('node:fs').readFileSync(
    require('node:path').join(__dirname, '..', '..', 'tests', 'fixtures', 'protocol', 'state.json'),
    'utf8'
  )
)

// The fixture has the odds for a base 3 attack only; the real host sends bases 1 to 6.
const point = (average, chanceOfZero) => ({ average, chanceOfZero })
state.tiles.deck.rows[0].odds = [1, 2, 3, 4, 5, 6].map((base) => ({
  baseAttack: base,
  normal: point(base + 0.125, 0.0625),
  advantage: point(base + 0.9, 0.0059),
  disadvantage: point(base - 0.6, 0.1211)
}))
state.tiles.damage.byRound = [29, 0, 12, 21, 8]

const lines = [
  { v: 1, type: 'hello', host: 'screenshots', mode: 'live' },
  {
    v: 1,
    type: 'status',
    journal: { file: 'journal-20261119-100000-1.ndjson', lines: 1935, badLines: 0, lagMs: 180 },
    rules: { state: 'loaded', issues: 0 },
    error: null
  },
  state
]
for (const line of lines) process.stdout.write(`${JSON.stringify(line)}\n`)
// The real host publishes its state every 250 ms and its status every second: said once, they are lost to a page that finishes loading
// after them (the app's first start is the slowest, and the photograph then shows "Waiting for the host"), so they are repeated.
const REPEAT_MS = 250
setInterval(() => {
  for (const line of lines.slice(1)) process.stdout.write(`${JSON.stringify(line)}\n`)
}, REPEAT_MS).unref()
process.stdin.resume()
process.stdin.on('end', () => process.exit(0))
