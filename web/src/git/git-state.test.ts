import { expect, test } from 'vitest'
import type { GitBranch, GitConnection } from '../api'
import { getPullRequestAddress } from './git-state'

function createOpenBranch(address: string, name: string) {
  const main = { name: 'main', isMain: true } as GitBranch
  const branch = name === 'main' ? main : ({ name, isMain: false } as GitBranch)
  return { connection: { address, branches: [main, branch] } as GitConnection, branch }
}

test('a pull request goes from the open branch to the main one', () => {
  const address = 'https://github.com/our-company/backend'
  expect(getPullRequestAddress(createOpenBranch(address, 'docs/setup'))).toBe(`${address}/compare/main...docs/setup`)
  expect(getPullRequestAddress(createOpenBranch(address, 'main'))).toBeUndefined()
  expect(getPullRequestAddress(createOpenBranch('file:///repositories/backend', 'docs/setup'))).toBeUndefined()
})
