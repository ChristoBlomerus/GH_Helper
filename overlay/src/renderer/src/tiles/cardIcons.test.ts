import { describe, expect, test } from 'vitest'
import { iconFor } from './cardIcons'

describe('iconFor', () => {
  test('gives the sprites the cards use a glyph, a tone and a meaning', () => {
    expect(iconFor('Attack')).toEqual({ glyph: '⚔', tone: 'attack', label: 'Attack' })
    expect(iconFor('Heal')).toMatchObject({ tone: 'heal' })
    expect(iconFor('Stun')).toMatchObject({ glyph: 'Stn', tone: 'bad' })
    expect(iconFor('Strengthen')).toMatchObject({ tone: 'good' })
  })

  test('draws an element as its letter in its colour, and a consumed one in brackets', () => {
    expect(iconFor('Fire')).toEqual({ glyph: 'F', tone: 'fire', label: 'Fire' })
    expect(iconFor('Dark')).toMatchObject({ glyph: 'D', tone: 'dark' })
    expect(iconFor('ConsumeIce')).toEqual({ glyph: '(I)', tone: 'ice', label: 'Consume Ice' })
    expect(iconFor('ConsumeAny')).toMatchObject({ glyph: '(✺)' })
  })

  test('shows a sprite it does not know by its name', () => {
    expect(iconFor('Sparkle')).toEqual({ glyph: 'Sparkle', tone: 'plain', label: 'Sparkle' })
    expect(iconFor('ConsumeSparkle')).toMatchObject({ glyph: 'ConsumeSparkle' })
  })

  test('does not take the name of an inherited object member for a sprite', () => {
    expect(iconFor('constructor')).toMatchObject({ glyph: 'constructor', tone: 'plain' })
    expect(iconFor('toString')).toMatchObject({ glyph: 'toString', tone: 'plain' })
  })
})
