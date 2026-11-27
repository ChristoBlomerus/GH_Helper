import { useEffect } from 'react'

/**
 * Supplies a mouse press that Windows threw away.
 *
 * The overlay window never takes the keyboard (the game keeps it), so Chromium tells Windows not to activate it on a click. When a
 * click lands on the window itself rather than on Chromium's hidden child window, Chromium answers "don't activate and eat it"
 * (`MA_NOACTIVATEANDEAT`): Windows drops the button-down and still delivers the moves and the button-up. The page then sees no
 * `pointerdown`, so a tile can't be dragged and a button can't be clicked (the edit bar's counters show `down` stuck while `up`
 * rises). Whether that child window is there varies, which is why it comes and goes.
 *
 * Making the window activatable would end it, but then a click on the overlay would take focus from the game, which a Unity game in
 * a borderless window may answer by minimizing. So instead, while the overlay takes the mouse, this watches for what is left of a
 * lost press: the first move with the left button held and no press before it gets the press supplied right there, so a drag starts;
 * a button-up with no press before it becomes a click. A press that did arrive is left to the browser.
 */

/** Fired on the window each time a press (`detail: 'press'`) or a click (`detail: 'click'`) is supplied; the edit bar counts them. */
export const RECOVERED_EVENT = 'ghcoach:recovered-press'

export type RecoveredKind = 'press' | 'click'

const LEFT_BUTTON = 0
const LEFT_HELD = 1

/** The events this module dispatched itself, so its own listeners and the diagnostics can tell them from the real ones. */
const supplied = new WeakSet<Event>()

/** True for an event this module supplied in place of a lost one. */
export function isRecovered(event: Event): boolean {
  return supplied.has(event)
}

function mouseInit(event: PointerEvent, buttons: number): MouseEventInit {
  return {
    bubbles: true,
    cancelable: true,
    composed: true,
    view: event.view,
    clientX: event.clientX,
    clientY: event.clientY,
    screenX: event.screenX,
    screenY: event.screenY,
    ctrlKey: event.ctrlKey,
    shiftKey: event.shiftKey,
    altKey: event.altKey,
    metaKey: event.metaKey,
    button: LEFT_BUTTON,
    buttons
  }
}

/** Starts watching `view` for lost presses; returns the function that stops it (safe to call more than once). */
export function recoverLostPresses(view: Window): () => void {
  // A press is in progress: one the browser saw, or one supplied here (then `suppliedOn` is where it started).
  let pressed = false
  let suppliedOn: EventTarget | null = null
  const pendingClicks = new Set<ReturnType<typeof setTimeout>>()

  const isRealMouse = (event: PointerEvent): boolean =>
    event.pointerType === 'mouse' && !supplied.has(event)

  const dispatch = (target: EventTarget, event: Event): void => {
    supplied.add(event)
    target.dispatchEvent(event)
  }

  const report = (kind: RecoveredKind): void => {
    view.dispatchEvent(new CustomEvent<RecoveredKind>(RECOVERED_EVENT, { detail: kind }))
  }

  const forget = (): void => {
    pressed = false
    suppliedOn = null
  }

  const onDown = (event: PointerEvent): void => {
    if (!isRealMouse(event) || event.button !== LEFT_BUTTON) return
    pressed = true
    suppliedOn = null
  }

  const onMove = (event: PointerEvent): void => {
    if (!isRealMouse(event)) return
    if ((event.buttons & LEFT_HELD) === 0) {
      forget() // a release this page never saw
      return
    }
    if (pressed || event.target === null) return
    pressed = true
    suppliedOn = event.target
    // Synchronously, during the move's capture phase, so a drag library has its listeners in place for this move's mousemove.
    dispatch(
      event.target,
      new PointerEvent('pointerdown', {
        ...mouseInit(event, LEFT_HELD),
        pointerId: event.pointerId,
        pointerType: 'mouse',
        isPrimary: event.isPrimary
      })
    )
    dispatch(event.target, new MouseEvent('mousedown', mouseInit(event, LEFT_HELD)))
    report('press')
  }

  const onUp = (event: PointerEvent): void => {
    if (!isRealMouse(event) || event.button !== LEFT_BUTTON) return
    const target = event.target
    const lostClick = target !== null && (!pressed || suppliedOn === target)
    forget()
    if (target === null || !lostClick) return
    // After the button-up's own mouseup, as a real click comes.
    const timer = setTimeout(() => {
      pendingClicks.delete(timer)
      dispatch(target, new MouseEvent('click', { ...mouseInit(event, 0), detail: 1 }))
      report('click')
    }, 0)
    pendingClicks.add(timer)
  }

  const listeners = [
    ['pointerdown', onDown],
    ['pointermove', onMove],
    ['pointerup', onUp],
    ['pointercancel', forget]
  ] as const
  for (const [type, listener] of listeners) view.addEventListener(type, listener, true)

  return () => {
    for (const [type, listener] of listeners) view.removeEventListener(type, listener, true)
    for (const timer of pendingClicks) clearTimeout(timer)
    pendingClicks.clear()
    forget()
  }
}

/** Supplies lost presses while `enabled` (the overlay takes the mouse only in edit mode). */
export function useLostPressRecovery(enabled: boolean): void {
  useEffect(() => (enabled ? recoverLostPresses(window) : undefined), [enabled])
}
