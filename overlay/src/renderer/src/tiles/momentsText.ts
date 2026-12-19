import type { TileSet } from '../../../shared/protocol'

type Series = TileSet['moments']['series']
type Moment = TileSet['moments']['all'][number]

export interface Timeline {
  width: number
  height: number
  /** The plot's left and right edges. */
  left: number
  right: number
  /** The 0, 50 and 100 percent lines. */
  grid: { label: string; y: number }[]
  /** The rounds named under the plot: all of them, or every few when there are many. */
  ticks: { round: number; x: number }[]
  /** The win chance line, one path for each run of rounds that has a chance. */
  paths: string[]
  /** A moment each, under the line in its round; two in one round stand side by side. */
  marks: { key: string; kind: string; x: number; y: number; text: string }[]
}

const WIDTH = 520
const HEIGHT = 132
const LEFT = 34
const RIGHT = 512
const TOP = 8
const PLOT_BOTTOM = 100
const MARK_ROW = 114
const MARK_STEP = 8
const MOST_TICKS = 12

/** A moment's size as the tile says it, or null for one with no size (an exhaustion is not measured). */
export function momentSize(moment: Moment): string | null {
  if (moment.size === 0) return null
  const amount = Number(moment.size.toFixed(1))
  return moment.unit === 'points' ? `${amount} points` : `${amount} health`
}

/**
 * Where the timeline's parts go: the win chance at the start of each round as a line (broken where a round has no chance), and the moments
 * marked in their rounds. The rounds run from the first to the last that has a chance or a moment.
 */
export function timelineGeometry(series: Series, moments: readonly Moment[]): Timeline {
  const rounds = [...series.map((point) => point.round), ...moments.map((moment) => moment.round)]
  const first = Math.min(...rounds)
  const last = Math.max(...rounds)
  const xOf = (round: number): number =>
    last === first ? (LEFT + RIGHT) / 2 : LEFT + ((round - first) / (last - first)) * (RIGHT - LEFT)
  const yOf = (chance: number): number => TOP + (1 - chance) * (PLOT_BOTTOM - TOP)

  const step = Math.max(1, Math.ceil((last - first + 1) / MOST_TICKS))
  const ticks: Timeline['ticks'] = []
  for (let round = first; round <= last; round += step) ticks.push({ round, x: xOf(round) })

  const paths: string[] = []
  let run: string[] = []
  const flush = (): void => {
    if (run.length === 1) run.push(`${run[0].replace('M', 'L')}`)
    if (run.length > 0) paths.push(run.join(' '))
    run = []
  }
  for (const point of [...series].sort((a, b) => a.round - b.round)) {
    if (point.chance === null) {
      flush()
      continue
    }
    const at = `${xOf(point.round).toFixed(1)} ${yOf(point.chance).toFixed(1)}`
    run.push(run.length === 0 ? `M${at}` : `L${at}`)
  }
  flush()

  const seen = new Map<number, number>()
  const marks = moments.map((moment, index) => {
    const beside = seen.get(moment.round) ?? 0
    seen.set(moment.round, beside + 1)
    return {
      key: `${moment.round}-${moment.kind}-${index}`,
      kind: moment.kind,
      x: Math.min(RIGHT, xOf(moment.round) + beside * MARK_STEP),
      y: MARK_ROW,
      text: moment.text
    }
  })

  return {
    width: WIDTH,
    height: HEIGHT,
    left: LEFT,
    right: RIGHT,
    grid: [
      { label: '100%', y: yOf(1) },
      { label: '50%', y: yOf(0.5) },
      { label: '0%', y: yOf(0) }
    ],
    ticks,
    paths,
    marks
  }
}
