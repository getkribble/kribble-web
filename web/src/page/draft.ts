// Changes are only local until they are saved.
//
// `base` is the version on the server that the text was made from. The server refuses a save with any other base. Then
// the new version is loaded and merged. Changes on both sides to the same lines are a conflict, and the user chooses.

import type { MergeSegment, MergeTexts } from '../engine'
import { getErrorMessage, isConflict } from '../errors'

export interface TextVersion {
  text: string
  version: number
}

/** Tests replace these with a server of their own. */
export interface DraftDependencies {
  load(): Promise<TextVersion>
  save(text: string, baseVersion: number): Promise<{ version: number }>
  merge(texts: MergeTexts): MergeSegment[]
}

export type DraftState =
  | 'saved'
  | 'changed'
  | 'saving'
  | 'failed' // `errorMessage` has the reason. The text is kept.
  | 'conflict' // `mergeSegments` has the lines to choose from.

export class Draft {
  state: DraftState
  errorMessage = ''
  /** The merged text during a conflict. */
  mergeSegments: MergeSegment[] = []

  /** The version on the server that conflicts with the text. */
  private conflictingVersion: TextVersion | null = null
  private runningSave: Promise<void> | null = null

  constructor(
    public text: string,
    public base: TextVersion,
    private dependencies: DraftDependencies,
  ) {
    this.state = this.isSaved ? 'saved' : 'changed'
  }

  get isSaved() {
    return this.text === this.base.text
  }

  edit(text: string) {
    this.text = text
    if (this.state !== 'saving' && this.state !== 'conflict') this.setSavedOrChanged()
  }

  /** Saves the text, merged with other changes. True when everything is on the server. */
  async save(): Promise<boolean> {
    this.runningSave ??= this.saveUntilDone().finally(() => (this.runningSave = null))
    await this.runningSave
    return this.isSaved
  }

  /** Restores the last saved text, also when another user saved it. */
  async discard() {
    this.conflictingVersion = null
    this.text = this.base.text
    this.setSavedOrChanged()
    await this.refresh()
  }

  /** Merges a version that was saved on the server, unless this draft saved it. */
  async handleServerVersion(version: number) {
    // This may be the version of a save that is still running.
    await this.runningSave
    if (version > this.base.version) await this.mergeServerVersion()
  }

  async refresh() {
    await this.runningSave
    await this.mergeServerVersion()
  }

  /** Ends a conflict with the chosen text, and saves it. */
  async resolveConflict(text: string) {
    // The choice was made for this version. If there is a newer one, saving merges again.
    if (this.conflictingVersion) this.base = this.conflictingVersion
    this.conflictingVersion = null
    this.text = text
    this.setSavedOrChanged()
    return this.save()
  }

  /** Leaves a conflict unresolved. The next save finds it again. */
  postponeConflict() {
    this.conflictingVersion = null
    this.setSavedOrChanged()
  }

  private async saveUntilDone() {
    try {
      // Repeats when the text changes during the save, or when another user saved first.
      while (!this.isSaved) {
        this.setState('saving')
        const isAccepted = await this.sendToServer()
        if (isAccepted) continue

        const theirs = await this.dependencies.load()
        const segments = this.mergeWith(theirs)
        if (hasClash(segments)) {
          this.conflictingVersion = theirs
          this.mergeSegments = segments
          this.setState('conflict')
          return
        }
        this.applyMerge(theirs, segments)
      }
      this.setSavedOrChanged()
    } catch (error) {
      this.errorMessage = getErrorMessage(error)
      this.setState('failed')
    }
  }

  /** False when the server has a newer version than the base. */
  private async sendToServer() {
    const { text } = this
    try {
      const { version } = await this.dependencies.save(text, this.base.version)
      this.base = { text, version }
      return true
    } catch (error) {
      if (isConflict(error)) return false
      throw error
    }
  }

  /** Merges a newer version on the server. A conflict waits until the next save, to not interrupt the user. */
  private async mergeServerVersion() {
    if (this.conflictingVersion) return

    let theirs: TextVersion
    try {
      theirs = await this.dependencies.load()
    } catch {
      return // the next save finds the new version anyway
    }

    // A save that started meanwhile merges by itself.
    if (this.runningSave || this.conflictingVersion) return
    if (theirs.version <= this.base.version) return

    const segments = this.mergeWith(theirs)
    if (!hasClash(segments)) this.applyMerge(theirs, segments)
  }

  private mergeWith(theirs: TextVersion) {
    return this.dependencies.merge({ base: this.base.text, mine: this.text, theirs: theirs.text })
  }

  private applyMerge(theirs: TextVersion, segments: MergeSegment[]) {
    this.base = theirs
    this.text = segments.map((segment) => segment.text).join('')
    this.setSavedOrChanged()
  }

  private setSavedOrChanged() {
    this.setState(this.isSaved ? 'saved' : 'changed')
  }

  private setState(state: DraftState) {
    this.state = state
    if (state !== 'failed') this.errorMessage = ''
  }
}

function hasClash(segments: MergeSegment[]) {
  return segments.some((segment) => segment.isConflict)
}
