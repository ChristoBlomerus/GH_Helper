import { DASH, percent, signed } from './format'

/** A goal figure as its column says: a sign for a gain, a percent for a share, "round 3" for a round; anything else is a plain count. */
export function goalCell(value: number | null, unit: string): string {
  if (value === null) return DASH
  switch (unit) {
    case 'signed':
      return signed(value)
    case 'percent':
      return percent(value)
    case 'round':
      return `round ${value}`
    default:
      return String(value)
  }
}
