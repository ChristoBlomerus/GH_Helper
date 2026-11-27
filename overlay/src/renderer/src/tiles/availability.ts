/** A note a tile shows instead of its figures, and whether it is just waiting (quiet) or needs the player to do something (warn). */
export interface UnavailableNote {
  text: string
  tone: 'quiet' | 'warn'
}

/**
 * Why a tile that needs the live data and the rules has nothing to show, for the availability values the host sends
 * (docs/overlay-protocol.md). A tile with its own reasons (the Threat tile's missing board) adds them to these.
 */
export const UNAVAILABLE_NOTES: ReadonlyMap<string, UnavailableNote> = new Map<
  string,
  UnavailableNote
>([
  ['no-live', { text: 'Waiting for the first snapshot from the game.', tone: 'quiet' }],
  ['loading', { text: 'Loading the rules…', tone: 'quiet' }],
  [
    'missing',
    {
      text: 'The rules export was not found. In Gloomhaven, open Modding and choose Export YML.',
      tone: 'warn'
    }
  ],
  ['failed', { text: 'The rules export could not be read.', tone: 'warn' }]
])
