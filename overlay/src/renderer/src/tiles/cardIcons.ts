/**
 * How the game's sprites are drawn on a card here (docs/phase-4-plan.md §4e, E2): a short glyph or abbreviation and a tone for each, so a
 * card reads without the game's art, which is not in the export. A sprite this table does not know is shown by its name.
 */
export type IconTone =
  | 'attack'
  | 'move'
  | 'heal'
  | 'guard'
  | 'bad'
  | 'good'
  | 'fire'
  | 'ice'
  | 'air'
  | 'earth'
  | 'light'
  | 'dark'
  | 'plain'

export interface CardIcon {
  /** What is drawn in the badge: a symbol or a short word. */
  glyph: string
  tone: IconTone
  /** What the icon means, for the tooltip and for a screen reader. */
  label: string
}

const ELEMENTS = {
  Fire: ['F', 'fire'],
  Ice: ['I', 'ice'],
  Air: ['A', 'air'],
  Earth: ['E', 'earth'],
  Light: ['L', 'light'],
  Dark: ['D', 'dark']
} as const

const FIXED: Record<string, CardIcon> = {
  Attack: { glyph: '⚔', tone: 'attack', label: 'Attack' },
  Pierce: { glyph: '➤', tone: 'attack', label: 'Pierce' },
  Move: { glyph: '➜', tone: 'move', label: 'Move' },
  Jump: { glyph: '⤴', tone: 'move', label: 'Jump' },
  Flying: { glyph: '✈', tone: 'move', label: 'Flying' },
  Push: { glyph: '⇢', tone: 'move', label: 'Push' },
  Pull: { glyph: '⇠', tone: 'move', label: 'Pull' },
  Heal: { glyph: '✚', tone: 'heal', label: 'Heal' },
  Shield: { glyph: '◈', tone: 'guard', label: 'Shield' },
  Retaliate: { glyph: '↺', tone: 'guard', label: 'Retaliate' },
  Range: { glyph: '◎', tone: 'plain', label: 'Range' },
  Target: { glyph: '⌖', tone: 'plain', label: 'Target' },
  Loot: { glyph: '◆', tone: 'plain', label: 'Loot' },
  Summon: { glyph: '✦', tone: 'plain', label: 'Summon' },
  Aura: { glyph: '◌', tone: 'plain', label: 'Aura' },
  Command: { glyph: '⚑', tone: 'plain', label: 'Command' },
  Song: { glyph: '♪', tone: 'plain', label: 'Song' },
  Doom: { glyph: '☠', tone: 'bad', label: 'Doom' },
  Augment: { glyph: '✧', tone: 'plain', label: 'Augment' },
  Rolling: { glyph: '≈', tone: 'plain', label: 'Rolling modifier' },
  Round: { glyph: '⟳', tone: 'plain', label: 'Lasts the round' },
  Persistent: { glyph: '∞', tone: 'plain', label: 'Persistent' },
  Lost: { glyph: '✕', tone: 'bad', label: 'Lost' },
  Recover: { glyph: '↩', tone: 'heal', label: 'Recover a card' },
  Refresh: { glyph: '⟲', tone: 'plain', label: 'Refresh an item' },
  AA_Kill: { glyph: '☠', tone: 'bad', label: 'Kill' },
  XP1: { glyph: '★1', tone: 'light', label: 'Experience 1' },
  XP2: { glyph: '★2', tone: 'light', label: 'Experience 2' },
  InvSmallItem: { glyph: 'S', tone: 'plain', label: 'Small item' },
  InvOneHand: { glyph: '1H', tone: 'plain', label: 'One-handed item' },
  InvTwoHands: { glyph: '2H', tone: 'plain', label: 'Two-handed item' },
  Any: { glyph: '✺', tone: 'plain', label: 'Any element' },
  Stun: { glyph: 'Stn', tone: 'bad', label: 'Stun' },
  Immobilize: { glyph: 'Imm', tone: 'bad', label: 'Immobilize' },
  Poison: { glyph: 'Psn', tone: 'bad', label: 'Poison' },
  Muddle: { glyph: 'Mud', tone: 'bad', label: 'Muddle' },
  Wound: { glyph: 'Wnd', tone: 'bad', label: 'Wound' },
  Curse: { glyph: 'Cur', tone: 'bad', label: 'Curse' },
  Disarm: { glyph: 'Dis', tone: 'bad', label: 'Disarm' },
  Invisible: { glyph: 'Inv', tone: 'good', label: 'Invisible' },
  Strengthen: { glyph: 'Str', tone: 'good', label: 'Strengthen' },
  Bless: { glyph: 'Bls', tone: 'good', label: 'Bless' }
}

const CONSUME_PREFIX = 'Consume'

/** The badge for a sprite name: its own entry; an element's letter; a consumed element's letter in brackets; or, unknown, the name itself. */
export function iconFor(name: string): CardIcon {
  if (Object.hasOwn(FIXED, name)) return FIXED[name]
  if (Object.hasOwn(ELEMENTS, name)) return elementIcon(name as ElementName, name, false)
  if (name.startsWith(CONSUME_PREFIX)) {
    const consumed = name.slice(CONSUME_PREFIX.length)
    if (Object.hasOwn(ELEMENTS, consumed))
      return elementIcon(consumed as ElementName, `Consume ${consumed}`, true)
    if (consumed === 'Any') return { glyph: '(✺)', tone: 'plain', label: 'Consume any element' }
  }
  return { glyph: name, tone: 'plain', label: name }
}

type ElementName = keyof typeof ELEMENTS

function elementIcon(element: ElementName, label: string, consumed: boolean): CardIcon {
  const [letter, tone] = ELEMENTS[element]
  return { glyph: consumed ? `(${letter})` : letter, tone, label }
}
