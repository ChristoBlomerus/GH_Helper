import { z } from 'zod'
import { appStatusSchema } from '../shared/appStatus'
import { askViewSchema } from '../shared/ask'
import { cardSharingSchema, cardSharingViewSchema } from '../shared/cardSharing'
import {
  ASK_CHANNEL,
  CARD_SHARING_CHANNEL,
  CARD_SHARING_GET_CHANNEL,
  CARD_SHARING_SET_CHANNEL,
  CATALOGUE_CHANNEL,
  CATALOGUE_GET_CHANNEL,
  COMMAND_CHANNEL,
  DISPLAY_CHANNEL,
  DISPLAY_GET_CHANNEL,
  LAYOUT_GET_CHANNEL,
  LAYOUT_SAVE_CHANNEL,
  STATE_CHANNEL,
  STATUS_CHANNEL
} from '../shared/channels'
import type { GhCoachApi } from '../shared/ghcoachApi'
import {
  displayInfoSchema,
  EMPTY_LAYOUT_FILE,
  layoutCommandSchema,
  layoutFileSchema
} from '../shared/layout'
import { isOverlayMode, OVERLAY_MODE_CHANNEL } from '../shared/overlayMode'
import { catalogueMessageSchema, stateMessageSchema } from '../shared/protocol'

/** The part of Electron's `ipcRenderer` the bridge uses, so tests don't need Electron. */
export interface IpcLike {
  on(channel: string, listener: (event: unknown, value: unknown) => void): unknown
  removeListener(channel: string, listener: (event: unknown, value: unknown) => void): unknown
  invoke(channel: string, ...args: unknown[]): Promise<unknown>
}

type Parse<T> = (value: unknown) => { ok: true; value: T } | { ok: false }

/**
 * The renderer gets exactly the calls built here. Nothing generic (no send, no invoke) is exposed, and everything the main process
 * pushes is checked again here, so the page only ever sees values of the expected shape. The event object is never passed on.
 */
export function createBridge(ipc: IpcLike): GhCoachApi {
  function subscribe<T>(
    channel: string,
    parse: Parse<T>,
    callback: (value: T) => void
  ): () => void {
    const listener = (_event: unknown, value: unknown): void => {
      const parsed = parse(value)
      if (parsed.ok) callback(parsed.value)
    }
    ipc.on(channel, listener)
    return () => {
      ipc.removeListener(channel, listener)
    }
  }

  /** Asks main something; a wrong answer or a failed call gives `fallback`, so the page never has to handle a rejection. */
  async function ask<T>(
    channel: string,
    args: unknown[],
    parse: Parse<T>,
    fallback: T
  ): Promise<T> {
    try {
      const parsed = parse(await ipc.invoke(channel, ...args))
      return parsed.ok ? parsed.value : fallback
    } catch {
      return fallback
    }
  }

  return {
    onMode: (callback) =>
      subscribe(
        OVERLAY_MODE_CHANNEL,
        (value) => (isOverlayMode(value) ? { ok: true, value } : { ok: false }),
        callback
      ),
    onState: (callback) => subscribe(STATE_CHANNEL, bySchema(stateMessageSchema), callback),
    onStatus: (callback) => subscribe(STATUS_CHANNEL, bySchema(appStatusSchema), callback),
    onCatalogue: (callback) =>
      subscribe(CATALOGUE_CHANNEL, bySchema(catalogueMessageSchema), callback),
    onDisplay: (callback) => subscribe(DISPLAY_CHANNEL, bySchema(displayInfoSchema), callback),
    onCommand: (callback) => subscribe(COMMAND_CHANNEL, bySchema(layoutCommandSchema), callback),
    onAsk: (callback) => subscribe(ASK_CHANNEL, bySchema(askViewSchema), callback),
    onCardSharing: (callback) =>
      subscribe(CARD_SHARING_CHANNEL, bySchema(cardSharingViewSchema), callback),
    getCardSharing: () =>
      ask(CARD_SHARING_GET_CHANNEL, [], bySchema(cardSharingViewSchema.nullable()), null),
    setCardSharing: async (mode) => {
      // Checked here too, so the page cannot make main handle a value it never expected.
      if (!cardSharingSchema.safeParse(mode).success) return false
      return ask(CARD_SHARING_SET_CHANNEL, [mode], bySchema(z.boolean()), false)
    },
    getCatalogue: () =>
      ask(CATALOGUE_GET_CHANNEL, [], bySchema(catalogueMessageSchema.nullable()), null),
    getDisplay: () => ask(DISPLAY_GET_CHANNEL, [], bySchema(displayInfoSchema.nullable()), null),
    getLayout: () => ask(LAYOUT_GET_CHANNEL, [], bySchema(layoutFileSchema), EMPTY_LAYOUT_FILE),
    saveLayout: async (layout) => {
      // Checked here too, so the page cannot make main handle a value it never expected.
      if (!layoutFileSchema.safeParse(layout).success) return false
      return ask(LAYOUT_SAVE_CHANNEL, [layout], bySchema(z.boolean()), false)
    }
  }
}

function bySchema<T>(schema: z.ZodType<T>): Parse<T> {
  return (value) => {
    const result = schema.safeParse(value)
    return result.success ? { ok: true, value: result.data } : { ok: false }
  }
}
