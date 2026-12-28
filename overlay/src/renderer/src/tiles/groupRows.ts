import type { RowKind } from '../../../shared/protocol'

/** The row classes of a grouped table: a sub-row sits under its character, a total closes the group (§4n). */
export function groupRowClass(row: { kind: RowKind; owner: string | null }): string | undefined {
  if (row.kind === 'total') return 't-row--total'
  return row.owner !== null && (row.kind === 'summon' || row.kind === 'controlled')
    ? 't-row--sub'
    : undefined
}
