import { useEffect, useState } from 'react'
import type { AppStatus } from '../../../shared/appStatus'

/** A live journal that has not grown for this long is "quiet": the game is paused, in a menu, or closed. */
export const QUIET_AFTER_MS = 60_000

/**
 * True when the journal the host follows has not had a new line for a minute. The host does not report this (its `lagMs` is the delay
 * between the plugin writing a line and the host publishing it), so it is measured here, from when the line count last changed.
 * A replay is never quiet: its journal ends by design.
 */
export function useJournalQuiet(status: AppStatus | null): boolean {
  const journal = status?.run.state === 'running' ? status.status?.journal : null
  const following = journal !== null && journal !== undefined && status?.hostMode !== 'replay'
  const file = following ? journal.file : null
  const lines = following ? journal.lines : null
  // The journal position that has been still for a minute. A new position is not equal to it, so the journal is not quiet again
  // until a minute after the next change, with no need to reset anything when it moves.
  const position = following ? `${file}:${lines}` : null
  const [stillAt, setStillAt] = useState<string | null>(null)
  // Not following (host restarting, a replay, no journal) forgets it, so coming back to the same position waits a minute again.
  if (position === null && stillAt !== null) setStillAt(null)

  useEffect(() => {
    if (position === null) return undefined
    const timer = setTimeout(() => setStillAt(position), QUIET_AFTER_MS)
    return () => clearTimeout(timer)
  }, [position])

  return position !== null && stillAt === position
}
