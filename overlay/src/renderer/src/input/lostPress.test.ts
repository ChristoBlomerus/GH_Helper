import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RECOVERED_EVENT, isRecovered, recoverLostPresses } from './lostPress'

interface PointerInit {
  button?: number
  buttons?: number
  x?: number
  y?: number
  pointerType?: string
}

function pointer(type: string, init: PointerInit = {}): PointerEvent {
  return new PointerEvent(type, {
    bubbles: true,
    cancelable: true,
    composed: true,
    pointerId: 1,
    isPrimary: true,
    pointerType: init.pointerType ?? 'mouse',
    button: init.button ?? (type === 'pointermove' ? -1 : 0),
    buttons: init.buttons ?? 0,
    clientX: init.x ?? 10,
    clientY: init.y ?? 20
  })
}

let stop: () => void
let button: HTMLButtonElement
let elsewhere: HTMLDivElement
let seen: string[]

function watch(element: Element, name: string): void {
  for (const type of ['pointerdown', 'mousedown', 'click']) {
    element.addEventListener(type, (event) =>
      seen.push(`${name} ${type}${isRecovered(event) ? ' (recovered)' : ''}`)
    )
  }
}

beforeEach(() => {
  vi.useFakeTimers()
  seen = []
  button = document.createElement('button')
  elsewhere = document.createElement('div')
  document.body.append(button, elsewhere)
  watch(button, 'button')
  watch(elsewhere, 'elsewhere')
  stop = recoverLostPresses(window)
})

afterEach(() => {
  stop()
  button.remove()
  elsewhere.remove()
  vi.useRealTimers()
})

describe('a press Windows threw away', () => {
  it('is supplied where the pointer is on the first move with the left button held, so a drag starts', () => {
    const mousedown = vi.fn()
    button.addEventListener('mousedown', mousedown)

    button.dispatchEvent(pointer('pointermove', { buttons: 1, x: 30, y: 40 }))

    expect(seen).toEqual(['button pointerdown (recovered)', 'button mousedown (recovered)'])
    expect(mousedown.mock.calls[0][0]).toMatchObject({
      button: 0,
      buttons: 1,
      clientX: 30,
      clientY: 40,
      bubbles: true
    })
  })

  it('is supplied once per press, not once per move', () => {
    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))
    button.dispatchEvent(pointer('pointermove', { buttons: 1, x: 50 }))
    button.dispatchEvent(pointer('pointermove', { buttons: 1, x: 90 }))

    expect(seen).toEqual(['button pointerdown (recovered)', 'button mousedown (recovered)'])
  })

  it('turns a button-up with no press before it into a click, after the button-up’s own events', () => {
    button.dispatchEvent(pointer('pointerup'))
    expect(seen).toEqual([])

    vi.runAllTimers()

    expect(seen).toEqual(['button click (recovered)'])
  })

  it('clicks when a supplied press is released on the element it started on', () => {
    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))
    button.dispatchEvent(pointer('pointerup'))
    vi.runAllTimers()

    expect(seen).toEqual([
      'button pointerdown (recovered)',
      'button mousedown (recovered)',
      'button click (recovered)'
    ])
  })

  it('does not click when a supplied press is released somewhere else: that was a drag', () => {
    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))
    elsewhere.dispatchEvent(pointer('pointerup'))
    vi.runAllTimers()

    expect(seen).toEqual(['button pointerdown (recovered)', 'button mousedown (recovered)'])
  })

  it('says each time it supplies a press or a click', () => {
    const kinds: string[] = []
    const listener = (event: Event): void => {
      kinds.push((event as CustomEvent<string>).detail)
    }
    window.addEventListener(RECOVERED_EVENT, listener)

    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))
    elsewhere.dispatchEvent(pointer('pointerup'))
    button.dispatchEvent(pointer('pointerup'))
    vi.runAllTimers()
    window.removeEventListener(RECOVERED_EVENT, listener)

    expect(kinds).toEqual(['press', 'click'])
  })
})

describe('a press that arrived', () => {
  it('is left alone: nothing is supplied, and the browser’s own click is the only one', () => {
    button.dispatchEvent(pointer('pointerdown', { buttons: 1 }))
    button.dispatchEvent(pointer('pointermove', { buttons: 1, x: 60 }))
    button.dispatchEvent(pointer('pointerup'))
    vi.runAllTimers()

    expect(seen).toEqual(['button pointerdown'])
  })
})

describe('what it leaves alone', () => {
  it('ignores pen and touch, which Windows does not throw away like this', () => {
    button.dispatchEvent(pointer('pointermove', { buttons: 1, pointerType: 'pen' }))
    button.dispatchEvent(pointer('pointerup', { pointerType: 'touch' }))
    vi.runAllTimers()

    expect(seen).toEqual([])
  })

  it('ignores other buttons: a right-button release is not a click', () => {
    button.dispatchEvent(pointer('pointerup', { button: 2 }))
    vi.runAllTimers()

    expect(seen).toEqual([])
  })

  it('forgets a press whose release it never saw once a move comes with no button held', () => {
    button.dispatchEvent(pointer('pointerdown', { buttons: 1 }))
    button.dispatchEvent(pointer('pointermove', { buttons: 0 }))
    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))

    expect(seen).toEqual([
      'button pointerdown',
      'button pointerdown (recovered)',
      'button mousedown (recovered)'
    ])
  })

  it('forgets a press the system cancelled', () => {
    button.dispatchEvent(pointer('pointerdown', { buttons: 1 }))
    button.dispatchEvent(pointer('pointercancel'))
    button.dispatchEvent(pointer('pointerup'))
    vi.runAllTimers()

    expect(seen).toEqual(['button pointerdown', 'button click (recovered)'])
  })

  it('stops when told to, a click still waiting included, and can be told twice', () => {
    button.dispatchEvent(pointer('pointerup'))
    stop()
    stop()
    vi.runAllTimers()
    button.dispatchEvent(pointer('pointermove', { buttons: 1 }))

    expect(seen).toEqual([])
  })
})
