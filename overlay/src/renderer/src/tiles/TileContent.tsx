import type { AppStatus } from '../../../shared/appStatus'
import type { AskView } from '../../../shared/ask'
import type { TileId } from '../../../shared/layout'
import type { StateMessage } from '../../../shared/protocol'
import { AskTile } from './AskTile'
import { BoardTile } from './BoardTile'
import { CardsTile } from './CardsTile'
import { DamageTile } from './DamageTile'
import { DeckTile } from './DeckTile'
import { PaceTile } from './PaceTile'
import { Note, TileShell } from './parts'
import { SupportTile } from './SupportTile'
import { ThreatTile } from './ThreatTile'
import { WinTile } from './WinTile'

interface TileContentProps {
  id: TileId
  state: StateMessage | null
  status: AppStatus | null
  /** True when the live journal has stopped moving; only the Board tile says so. */
  quiet: boolean
  /** Where the "What should I do next?" question has got to; only the Ask tile shows it. */
  ask: AskView
}

const TITLES: Record<Exclude<TileId, 'board' | 'ask'>, string> = {
  damage: 'Damage',
  support: 'Support',
  pace: 'Pace',
  deck: 'Deck',
  threat: 'Threat',
  win: 'Win chance',
  cards: 'Cards'
}

/** What goes inside a tile's frame: the tile for its id, or a waiting note until the game has sent a first snapshot. */
export function TileContent({
  id,
  state,
  status,
  quiet,
  ask
}: TileContentProps): React.JSX.Element {
  if (id === 'board') return <BoardTile state={state} status={status} quiet={quiet} />
  // The question is asked of the live game, not of a snapshot, so this tile has no waiting note; the state only dates the answer.
  if (id === 'ask') return <AskTile view={ask} scenario={state?.scenario ?? null} />
  if (state === null) {
    return (
      <TileShell id={id} title={TITLES[id]}>
        <Note>Waiting for the first snapshot from the game.</Note>
      </TileShell>
    )
  }
  switch (id) {
    case 'damage':
      return <DamageTile tile={state.tiles.damage} resumedAtRound={state.scenario.resumedAtRound} />
    case 'support':
      return (
        <SupportTile tile={state.tiles.support} resumedAtRound={state.scenario.resumedAtRound} />
      )
    case 'pace':
      return <PaceTile tile={state.tiles.pace} />
    case 'deck':
      return <DeckTile tile={state.tiles.deck} />
    case 'threat':
      return <ThreatTile tile={state.tiles.threat} />
    case 'win':
      return <WinTile tile={state.tiles.win} />
    case 'cards':
      return <CardsTile tile={state.tiles.cards} />
  }
}
