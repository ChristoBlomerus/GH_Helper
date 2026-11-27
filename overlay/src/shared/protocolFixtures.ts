// Test support only: the golden protocol messages that the C# host tests also check (tests/fixtures/protocol).
// JSON imports, not file reads, so tests in the browser-like renderer environment can use them too.
import adviceBusy from '../../../tests/fixtures/protocol/advice-busy.json'
import advice from '../../../tests/fixtures/protocol/advice.json'
import hello from '../../../tests/fixtures/protocol/hello.json'
import pong from '../../../tests/fixtures/protocol/pong.json'
import stateEmpty from '../../../tests/fixtures/protocol/state-empty.json'
import state from '../../../tests/fixtures/protocol/state.json'
import statusError from '../../../tests/fixtures/protocol/status-error.json'
import status from '../../../tests/fixtures/protocol/status.json'
import { parseHostLine, type AdviceMessage, type StateMessage } from './protocol'

const FIXTURES = {
  advice,
  'advice-busy': adviceBusy,
  hello,
  pong,
  state,
  'state-empty': stateEmpty,
  status,
  'status-error': statusError
} as const

export type FixtureName = keyof typeof FIXTURES

/** The fixture as the host would write it: one line of JSON. */
export function fixtureLine(name: FixtureName): string {
  return JSON.stringify(FIXTURES[name])
}

/** An `advice` fixture, parsed (so it is exactly what the app receives). */
export function fixtureAdvice(name: 'advice' | 'advice-busy' = 'advice'): AdviceMessage {
  const parsed = parseHostLine(fixtureLine(name))
  if (parsed.kind !== 'message' || parsed.message.type !== 'advice')
    throw new Error(`fixture ${name} is not an advice message`)
  return parsed.message
}

/** A `state` fixture, parsed (so it is exactly what the app receives). */
export function fixtureState(name: 'state' | 'state-empty' = 'state'): StateMessage {
  const parsed = parseHostLine(fixtureLine(name))
  if (parsed.kind !== 'message' || parsed.message.type !== 'state')
    throw new Error(`fixture ${name} is not a state message`)
  return parsed.message
}
