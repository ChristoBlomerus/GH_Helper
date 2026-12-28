import type { AppStatus } from '../../../shared/appStatus'
import type { AskView } from '../../../shared/ask'
import type { TileId } from '../../../shared/layout'
import type { StateMessage } from '../../../shared/protocol'
import { AskTile } from './AskTile'
import { BoardTile } from './BoardTile'
import { CardsTile } from './CardsTile'
import { DamageTile } from './DamageTile'
import { DeckTile } from './DeckTile'
import { GoalTile } from './GoalTile'
import { MomentsTile } from './MomentsTile'
import { PaceTile } from './PaceTile'
import { Note, TileShell } from './parts'
import { RecordsTile } from './RecordsTile'
import { ReviewTile } from './ReviewTile'
import { SupportTile } from './SupportTile'
import { TeamTile } from './TeamTile'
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
  cards: 'Cards',
  review: 'Review',
  goal: 'Goal',
  moments: 'Key moments',
  records: 'Records',
  team: 'Team synergy'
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
      return (
        <DamageTile
          tile={state.tiles.damage}
          resumedAtRound={state.scenario.resumedAtRound}
          records={state.tiles.records}
        />
      )
    case 'support':
      return (
        <SupportTile
          tile={state.tiles.support}
          resumedAtRound={state.scenario.resumedAtRound}
          records={state.tiles.records}
        />
      )
    case 'pace':
      return <PaceTile tile={state.tiles.pace} />
    case 'deck':
      return <DeckTile tile={state.tiles.deck} sharing={state.scenario.sharing} />
    case 'threat':
      return <ThreatTile tile={state.tiles.threat} />
    case 'win':
      return <WinTile tile={state.tiles.win} />
    case 'cards':
      return <CardsTile tile={state.tiles.cards} sharing={state.scenario.sharing} />
    case 'review':
      return <ReviewTile tile={state.tiles.review} />
    case 'goal':
      return <GoalTile tile={state.tiles.goal} />
    case 'moments':
      return <MomentsTile tile={state.tiles.moments} records={state.tiles.records} />
    case 'records':
      return <RecordsTile tile={state.tiles.records} />
    case 'team':
      return <TeamTile tile={state.tiles.team} />
  }
}
