import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES } from './availability'
import { oneDecimal, percent } from './format'
import { Note, TileShell } from './parts'
import { Sparkline } from './Sparkline'

interface WinTileProps {
  tile: TileSet['win']
}

type Drivers = NonNullable<TileSet['win']['drivers']>
type ObjectiveRow = TileSet['win']['objectives'][number]

/** How a finished scenario reads. A surrender is neither a win nor a loss, so it takes the quiet tone. */
const OUTCOMES = new Map<string, { text: string; tone: string }>([
  ['win', { text: 'Won', tone: 't-moss' }],
  ['lose', { text: 'Lost', tone: 't-blood' }],
  ['resign', { text: 'Surrendered', tone: 't-muted' }]
])

const UNAVAILABLE = UNAVAILABLE_NOTES

const OBJECTIVE_NAMES = new Map([
  ['KillAllEnemies', 'Kill all enemies'],
  ['KillAllBosses', 'Kill all bosses'],
  ['ReachRound', 'Reach round'],
  ['LootX', 'Loot'],
  ['DestroyXObjects', 'Destroy objects'],
  ['XCharactersDie', 'Characters die']
])

/** Below this chance the figure is danger red, above the next one it is green (the same 25% as the Threat tile). */
const LOW = 0.25
const HIGH = 0.75
/** The host's longest horizon: a race this long is not limited by anything. */
const NO_LIMIT_ROUNDS = 90

function objectiveName(type: string): string {
  const known = OBJECTIVE_NAMES.get(type)
  if (known !== undefined) return known
  const words = type.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

function chanceTone(chance: number): string {
  if (chance < LOW) return 't-blood'
  return chance > HIGH ? 't-moss' : 't-amber'
}

function rounds(count: number): string {
  return `${oneDecimal(count)} ${count === 1 ? 'round' : 'rounds'}`
}

/** What ends the race, as the end of the drivers sentence. */
function limitPhrase(drivers: Drivers): string {
  if (drivers.roundsLeft >= NO_LIMIT_ROUNDS) return 'nothing limits it'
  const left = rounds(drivers.roundsLeft)
  const who = drivers.limitedByName ?? drivers.limitedById ?? 'one character'
  switch (drivers.limitKind) {
    case 'cards':
      return `cards last about ${left} (${who}’s cards first)`
    case 'health':
      return `health lasts about ${left} (${who} falls first)`
    case 'characters':
      return `enough characters fall in about ${left}`
    default:
      return `a round limit ends it in ${left}`
  }
}

/** The number's reasons in one sentence: what has to be done, at what pace, and what runs out first. */
function driversSentence(drivers: Drivers): string {
  const parts: string[] = []
  if (drivers.damageNeeded !== null) {
    const pace = `the party deals about ${oneDecimal(drivers.partyDamagePerRound)} a round`
    const time =
      drivers.roundsNeeded === null
        ? 'and cannot finish in time'
        : `so about ${rounds(drivers.roundsNeeded)}`
    parts.push(`Needs about ${oneDecimal(drivers.damageNeeded)} enemy health`, `${pace}, ${time}`)
  } else if (drivers.roundsToSurvive !== null) {
    const more = oneDecimal(drivers.roundsToSurvive)
    parts.push(
      `Needs the party to last ${more} more ${drivers.roundsToSurvive === 1 ? 'round' : 'rounds'}`
    )
  }
  parts.push(limitPhrase(drivers))
  return `${parts.join('; ')}.`
}

function ObjectiveLine({ row }: { row: ObjectiveRow }): React.JSX.Element {
  const progress = row.complete ? 1 : row.progress
  return (
    <tr className={row.modelled ? undefined : 't-objective--unmodelled'}>
      <th scope="row" className="t-name">
        {objectiveName(row.type)}
        {row.result === 'lose' && <span className="t-tag">lose</span>}
        {row.optional && <span className="t-tag">optional</span>}
      </th>
      <td className="t-col-bar">
        {progress !== null && (
          <span className="t-bar" aria-hidden="true">
            <span
              data-testid="objective-bar"
              className={row.complete ? 't-bar__fill t-bar__fill--done' : 't-bar__fill'}
              style={{ width: `${progress * 100}%` }}
            />
          </span>
        )}
      </td>
      <td className="t-num">
        {row.complete ? (
          <span className="t-moss">done</span>
        ) : (
          <span>{row.detail ?? (row.progress === null ? '' : percent(row.progress))}</span>
        )}
        {!row.modelled && <span className="t-sub">no estimate</span>}
      </td>
    </tr>
  )
}

function Headline({ tile }: WinTileProps): React.JSX.Element | null {
  if (tile.availability === 'over') {
    const outcome = OUTCOMES.get(tile.result ?? '') ?? OUTCOMES.get('lose')!
    return <span className={`t-win-chance ${outcome.tone}`}>{outcome.text}</span>
  }
  if (tile.chance === null) return null
  return <span className={`t-win-chance ${chanceTone(tile.chance)}`}>{percent(tile.chance)}</span>
}

/**
 * The chance the party wins this scenario, how it moved round by round, the objectives it is judged against, and one sentence on why.
 * It is an estimate from a hand-tuned damage race, so it says so.
 */
export function WinTile({ tile }: WinTileProps): React.JSX.Element {
  const unavailable = UNAVAILABLE.get(tile.availability)
  if (unavailable !== undefined) {
    return (
      <TileShell id="win" title="Win chance">
        <Note tone={unavailable.tone}>{unavailable.text}</Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="win" title="Win chance">
      <div className="t-win-head">
        <Headline tile={tile} />
        <Sparkline
          values={tile.byRound}
          firstRound={tile.firstRound}
          label="Win chance at the start of each round"
          max={1}
          format={percent}
        />
      </div>
      {tile.availability === 'unmodelled' && (
        <Note>
          No estimate for this scenario’s objectives yet: their progress is shown, but not a chance.
        </Note>
      )}
      {tile.objectives.length > 0 && (
        <table className="t-table">
          <thead>
            <tr>
              <th scope="col">
                <span className="t-sr">Objective</span>
              </th>
              <th scope="col" className="t-col-bar">
                <span className="t-sr">Progress</span>
              </th>
              <th scope="col">
                <span className="t-sr">Detail</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {tile.objectives.map((row, index) => (
              <ObjectiveLine key={`${row.type}-${row.result}-${index}`} row={row} />
            ))}
          </tbody>
        </table>
      )}
      {tile.availability !== 'over' && tile.drivers !== null && (
        <p className="t-win-drivers" data-testid="win-drivers">
          {driversSentence(tile.drivers)}
        </p>
      )}
      {!tile.objectivesKnown && (
        <Note>
          Objectives assumed: kill all enemies. Update GhCoach and the game plugin to read the
          scenario’s own.
        </Note>
      )}
      <p className="t-foot t-muted">
        An estimate from a damage race: what the party can still deal, before shields, against the
        enemy health and the rounds its cards and health last. Rooms not yet opened may hold more
        enemies.
      </p>
    </TileShell>
  )
}
