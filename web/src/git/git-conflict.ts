import { type Ref, shallowRef } from 'vue'
import { type MergeSegment, mergeTexts } from '../engine'
import type { SpaceState } from '../space/space'

interface GitConflict {
  branchId: string
  /** The version of the page that the choice is for. */
  version: number
  segments: MergeSegment[]
}

export function useGitConflict(space: SpaceState, path: Ref<string>) {
  const conflict = shallowRef<GitConflict | null>(null)

  async function open() {
    const branchId = space.git.findOpenBranch(path.value)!.branch.id
    const { version, ...texts } = await space.api.getGitConflict(branchId, path.value)
    conflict.value = { branchId, version, segments: mergeTexts(texts) }
  }

  async function resolve(text: string) {
    const { branchId, version } = conflict.value!
    await space.api.resolveGitConflict(branchId, { path: path.value, text, baseVersion: version })
    await space.load()
    close()
  }

  function close() {
    conflict.value = null
  }

  return { conflict, open, resolve, close }
}
