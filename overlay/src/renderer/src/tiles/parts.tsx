import type { ReactNode } from 'react'
import type { TileId } from '../../../shared/layout'
import { allHandsShared, type Sharing } from './sharingText'
import './tileContent.css'

interface TileShellProps {
  id: TileId
  title: string
  children: ReactNode
}

/**
 * What every tile is wrapped in: its title (hidden in edit mode, where the frame's title bar says it) and the test id the page and
 * the end-to-end tests find it by.
 */
export function TileShell({ id, title, children }: TileShellProps): React.JSX.Element {
  return (
    <div className="t-shell" data-testid={`tile-${id}`}>
      <h2 className="t-title">{title}</h2>
      {children}
    </div>
  )
}

/** A short line where the data would be: why there is none yet, or what to do about it. */
export function Note({
  children,
  tone = 'quiet'
}: {
  children: ReactNode
  tone?: 'quiet' | 'warn'
}): React.JSX.Element {
  return <p className={tone === 'warn' ? 't-note t-note--warn' : 't-note'}>{children}</p>
}

/**
 * Said under the totals of a scenario that was resumed from a save: the journal, and so every figure, starts at that round, while
 * the game's own end-of-scenario table counts the rounds before it too.
 */
export function ResumedNote({
  resumedAtRound
}: {
  resumedAtRound?: number | null
}): React.JSX.Element | null {
  if (resumedAtRound === undefined || resumedAtRound === null) return null
  return <p className="t-sub">Counted from round {resumedAtRound}: the game was resumed.</p>
}

/** A footnote that says all hands are shared when they are (docs/phase-4-plan.md §4c C8); nothing otherwise. */
export function SharingNote({
  sharing,
  text
}: {
  sharing: Sharing
  text: string
}): React.JSX.Element | null {
  if (!allHandsShared(sharing)) return null
  return (
    <p className="t-foot t-muted" data-testid="sharing-note">
      {text}
    </p>
  )
}

/** The first cell of a character's row: the name, marked when it is a hero's summon. */
export function RowName({
  name,
  isSummon = false,
  detail
}: {
  name: string
  isSummon?: boolean
  /** A small line under the name. */
  detail?: string
}): React.JSX.Element {
  return (
    <th scope="row" className="t-name">
      {name}
      {isSummon && <span className="t-tag">summon</span>}
      {detail !== undefined && detail !== '' && <span className="t-sub">{detail}</span>}
    </th>
  )
}
