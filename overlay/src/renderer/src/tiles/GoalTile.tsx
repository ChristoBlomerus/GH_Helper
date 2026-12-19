import type { TileSet } from '../../../shared/protocol'
import { goalCell } from './goalText'
import { Note, RowName, TileShell } from './parts'

type Group = TileSet['goal']['groups'][number]

interface GoalTileProps {
  tile: TileSet['goal']
}

function GoalGroup({ group }: { group: Group }): React.JSX.Element {
  return (
    <section className="t-goal" data-testid={`goal-${group.kind}`}>
      <h3 className="t-goal__title">{group.title}</h3>
      {group.note !== null && <p className="t-sub t-goal__note">{group.note}</p>}
      {group.rows.length > 0 && (
        <table className="t-table">
          <thead>
            <tr>
              <th scope="col">
                <span className="t-sr">Character</span>
              </th>
              {group.columns.map((column) => (
                <th key={column.key} scope="col">
                  {column.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {group.rows.map((row) => (
              <tr key={row.id}>
                <RowName name={row.name} isSummon={row.isSummon} />
                {group.columns.map((column, index) => {
                  const value = row.cells[index] ?? null
                  return (
                    <td
                      key={column.key}
                      className={value === null ? 't-num t-muted' : 't-num t-big'}
                      data-testid={`goal-${group.kind}-${row.id}-${column.key}`}
                    >
                      {goalCell(value, column.unit)}
                    </td>
                  )
                })}
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}

/**
 * Who did what for the scenario's own goal (docs/phase-4-review-plan.md §4j): a group for each kind of win objective it lists, with the
 * figures that matter for that goal, a row for each character. Objectives it has no figures for (destroy, plates, escape) have no group.
 */
export function GoalTile({ tile }: GoalTileProps): React.JSX.Element {
  if (tile.availability === 'no-live') {
    return (
      <TileShell id="goal" title="Goal">
        <Note>Waiting for the first snapshot of the scenario</Note>
      </TileShell>
    )
  }
  if (tile.groups.length === 0) {
    return (
      <TileShell id="goal" title="Goal">
        <Note>No figures for this scenario’s goal yet</Note>
      </TileShell>
    )
  }
  return (
    <TileShell id="goal" title="Goal">
      {tile.groups.map((group) => (
        <GoalGroup key={group.kind} group={group} />
      ))}
    </TileShell>
  )
}
