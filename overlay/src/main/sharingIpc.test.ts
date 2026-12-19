// @vitest-environment node
import { describe, expect, test, vi, type Mock } from 'vitest'
import type { CardSharing, CardSharingView } from '../shared/cardSharing'
import { CARD_SHARING_GET_CHANNEL, CARD_SHARING_SET_CHANNEL } from '../shared/channels'
import type { IpcHandler } from './layoutIpc'
import { registerSharingIpc } from './sharingIpc'

const OVERLAY = { name: 'the overlay page' }
const STRANGER = { name: 'some other page' }
const VIEW: CardSharingView = { mode: 'all', canChoose: true }

interface Setup {
  call(channel: string, sender: unknown, ...args: unknown[]): unknown
  choose: Mock<(mode: CardSharing) => Promise<boolean>>
  handlers: Map<string, IpcHandler>
}

function setup(chosen = true): Setup {
  const handlers = new Map<string, IpcHandler>()
  const choose = vi.fn<(mode: CardSharing) => Promise<boolean>>(() => Promise.resolve(chosen))
  registerSharingIpc(
    { handle: (channel, handler) => handlers.set(channel, handler) },
    { owns: (sender) => sender === OVERLAY, view: () => VIEW, choose }
  )
  const call = (channel: string, sender: unknown, ...args: unknown[]): unknown => {
    const handler = handlers.get(channel)
    if (handler === undefined) throw new Error(`nothing handles ${channel}`)
    return handler({ sender }, ...args)
  }
  return { call, choose, handlers }
}

describe('registerSharingIpc', () => {
  test('handles exactly the card sharing get and set channels', () => {
    const { handlers } = setup()

    expect([...handlers.keys()].sort()).toEqual(
      [CARD_SHARING_GET_CHANNEL, CARD_SHARING_SET_CHANNEL].sort()
    )
  })

  test('tells the overlay page the choice and whether it can be made', () => {
    expect(setup().call(CARD_SHARING_GET_CHANNEL, OVERLAY)).toEqual(VIEW)
  })

  test('tells any other page nothing', () => {
    expect(setup().call(CARD_SHARING_GET_CHANNEL, STRANGER)).toBeNull()
  })

  test.each(['yours', 'all', 'none'] as const)(
    'passes the overlay page’s choice of %s on, and says it was made',
    async (mode) => {
      const { call, choose } = setup()

      await expect(call(CARD_SHARING_SET_CHANNEL, OVERLAY, mode)).resolves.toBe(true)

      expect(choose.mock.calls).toEqual([[mode]])
    }
  )

  test('says so when the choice could not be made', async () => {
    const { call, choose } = setup(false)

    await expect(call(CARD_SHARING_SET_CHANNEL, OVERLAY, 'none')).resolves.toBe(false)

    expect(choose).toHaveBeenCalledTimes(1)
  })

  test('changes nothing for another page', async () => {
    const { call, choose } = setup()

    await expect(call(CARD_SHARING_SET_CHANNEL, STRANGER, 'all')).resolves.toBe(false)

    expect(choose).not.toHaveBeenCalled()
  })

  test.each([['everyone'], [''], [null], [undefined], [3], [{ mode: 'all' }]])(
    'refuses a choice that is not one of the three (%j)',
    async (value) => {
      const { call, choose } = setup()

      await expect(call(CARD_SHARING_SET_CHANNEL, OVERLAY, value)).resolves.toBe(false)

      expect(choose).not.toHaveBeenCalled()
    }
  )
})
