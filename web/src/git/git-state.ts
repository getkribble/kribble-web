import { computed, onScopeDispose, shallowRef } from 'vue'
import type { GitBranch, GitConnection, SpaceApi } from '../api'
import { isInFolder } from '../paths'

/** During a fetch or commit. */
const POLL_INTERVAL_MS = 1000
/** While a page waits because the git host refused it or is unreachable. */
const WAITING_POLL_INTERVAL_MS = 30_000

export interface OpenBranch {
  connection: GitConnection
  branch: GitBranch
}

export function createGitState(slug: string, api: SpaceApi) {
  const connections = shallowRef<GitConnection[]>([])
  /** The beginnings of repository addresses that the server allows. Null until loaded, which is only for owners. */
  const allowedAddresses = shallowRef<string[] | null>(null)

  /** The main branches of all connections, or the only branch of the space of another branch. */
  const openBranches = computed<OpenBranch[]>(() =>
    connections.value.flatMap((connection) =>
      connection.branches.filter((branch) => branch.space === slug).map((branch) => ({ connection, branch }))))

  /** Pages that should be in git but aren't, except for those saved a moment ago. */
  const waitingPaths = computed(() =>
    new Set(openBranches.value.flatMap(({ branch }) => (branch.isSyncing ? [] : branch.uncommittedPaths))))
  const conflictingPaths = computed(() => new Set(openBranches.value.flatMap(({ branch }) => branch.conflictingPaths)))

  let pollTimer: ReturnType<typeof setTimeout> | undefined
  let isClosed = false
  onScopeDispose(() => {
    isClosed = true
    clearTimeout(pollTimer)
  })

  /** Loads the connections, and repeats this until everything is in git. */
  async function load() {
    clearTimeout(pollTimer)
    connections.value = await api.getGitConnections()
    clearTimeout(pollTimer) // of a concurrent load
    const isSyncing = openBranches.value.some(({ branch }) => branch.isSyncing)
    if (isClosed || (!isSyncing && waitingPaths.value.size === 0)) return

    // A failed request ends the polling. The next change in the space loads everything again.
    pollTimer = setTimeout(() => load().catch(() => {}), isSyncing ? POLL_INTERVAL_MS : WAITING_POLL_INTERVAL_MS)
  }

  async function loadAllowedAddresses() {
    allowedAddresses.value = await api.getAllowedGitAddresses()
  }

  /** Undefined for a page or folder that is only in Kribble. */
  function findOpenBranch(path: string) {
    return openBranches.value.find(({ connection }) => isInFolder(path, connection.folder))
  }

  return {
    connections,
    allowedAddresses,
    openBranches,
    waitingPaths,
    conflictingPaths,
    load,
    loadAllowedAddresses,
    findOpenBranch,
  }
}

/** "our-company/backend", from "https://github.com/our-company/backend". */
export function getRepositoryName(connection: GitConnection) {
  return new URL(connection.address).pathname.slice(1)
}

/** Where the git host creates a pull request. Undefined for the main branch, and for a host without a website. */
export function getPullRequestAddress({ connection, branch }: OpenBranch) {
  if (branch.isMain || !connection.address.startsWith('http')) return undefined
  const mainBranch = connection.branches.find((other) => other.isMain)!
  return `${connection.address}/compare/${encodeURI(mainBranch.name)}...${encodeURI(branch.name)}`
}
