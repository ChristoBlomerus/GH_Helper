import { useCallback, useState } from 'react'
import type { AskView } from '../../../shared/ask'
import type { Page } from './Toolbar'

export interface PageController {
  /** What the overlay shows, in the game and while Shift+F9 is on. */
  page: Page
  select(page: Page): void
  showHome(): void
}

/** The id of the question a view is about; null before the first question, and for one that failed. */
function questionId(view: AskView): number | null {
  if (view.phase === 'asking') return view.id
  return view.phase === 'answered' ? view.message.id : null
}

/**
 * Whether going from `before` to `after` means a new question was asked: one with an id not shown before, or a failure straight away,
 * when there is no host to ask. A failure that ends a question already asked (no answer in time, the host stopped) is not a new one.
 */
function isNewQuestion(before: AskView, after: AskView): boolean {
  if (after.phase === 'failed') return before.phase !== 'asking'
  const id = questionId(after)
  return id !== null && id !== questionId(before)
}

/**
 * The page the overlay shows. It stays as the player left it, in the game and through Shift+F9, until another one is picked. A new
 * question (F10) while another tile's full view is up turns to the What next? view, where its answer is; on Home the What next? tile
 * has it.
 */
export function usePage(ask: AskView): PageController {
  const [page, select] = useState<Page>('home')
  const [seen, setSeen] = useState(ask)
  if (ask !== seen) {
    setSeen(ask)
    if (page !== 'home' && isNewQuestion(seen, ask)) select('ask')
  }
  const showHome = useCallback(() => select('home'), [])
  return { page, select, showHome }
}
