/**
 * What Home says in the game when every tile has been removed from it. F9 did show the overlay: there is just nothing on it, and with the
 * mouse passing through to the game that looks the same as it not opening (docs/phase-4-play-plan.md §4m M1).
 */
export function EmptyHome(): React.JSX.Element {
  return (
    <p className="empty-home" role="status">
      No tiles on Home. Shift+F9 to add tiles.
    </p>
  )
}
