interface SparklineProps {
  /** One value per round, oldest first. */
  values: readonly number[]
  /** The round the first value belongs to (for the screen reader). */
  firstRound: number
  /** What the values are, for the screen reader: "Effective damage per round". */
  label: string
  /** The value that touches the top, for a figure with a known ceiling (a chance is at most 1). It grows past this if a value is higher. Default: 1. */
  max?: number
  /** How a value reads aloud. Default: the number as it is. */
  format?: (value: number) => string
}

const WIDTH = 120
const HEIGHT = 28
const PAD = 3

/** A small inline-SVG line of one value per round, with the latest round marked. No chart library: this is all it ever has to do. */
export function Sparkline({
  values,
  firstRound,
  label,
  max = 1,
  format = String
}: SparklineProps): React.JSX.Element | null {
  if (values.length === 0) return null
  const highest = Math.max(max, ...values)
  const x = (index: number): number =>
    values.length === 1 ? WIDTH / 2 : PAD + (index * (WIDTH - 2 * PAD)) / (values.length - 1)
  const y = (value: number): number => HEIGHT - PAD - (value / highest) * (HEIGHT - 2 * PAD)
  const points = values.map((value, index) => `${x(index).toFixed(1)},${y(value).toFixed(1)}`)
  const lastIndex = values.length - 1
  const description = values
    .map((value, index) => `round ${firstRound + index} ${format(value)}`)
    .join(', ')

  return (
    <svg
      className="t-spark"
      width={WIDTH}
      height={HEIGHT}
      viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
      role="img"
      aria-label={`${label}: ${description}`}
    >
      {values.length > 1 && (
        <>
          <polygon
            className="t-spark__area"
            points={`${PAD},${HEIGHT - PAD} ${points.join(' ')} ${x(lastIndex).toFixed(1)},${HEIGHT - PAD}`}
          />
          <polyline className="t-spark__line" points={points.join(' ')} />
        </>
      )}
      <circle className="t-spark__now" cx={x(lastIndex)} cy={y(values[lastIndex])} r={2.5} />
    </svg>
  )
}
