import type { CompletionContext, CompletionResult } from '@codemirror/autocomplete'
import { toLinkAddress } from '../paths'

export interface LinkTarget {
  relativePath: string
  /** Empty for a file. */
  title: string
}

/** Completes the address in a link, after "](" or "](<". */
export function createLinkCompletion(getLinkTargets: () => LinkTarget[]) {
  return (context: CompletionContext): CompletionResult | null => {
    const match = context.matchBefore(/\]\(<?[^)>\n]*/)
    if (!match) return null

    const hasOpenBracket = match.text.startsWith('](<')
    const typedAddress = match.text.slice(hasOpenBracket ? 3 : 2)
    const options = getLinkTargets().map((target) => ({
      label: hasOpenBracket ? target.relativePath : toLinkAddress(target.relativePath),
      detail: target.title,
    }))
    return { from: context.pos - typedAddress.length, options }
  }
}
