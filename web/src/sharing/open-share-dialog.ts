import { shallowRef } from 'vue'

export interface ShareRequest {
  /** The slug of the space. */
  space: string
  /** Empty for the whole space. */
  path: string
  title: string
  kind: 'page' | 'folder' | 'space'
}

/** ShareDialog.vue shows it. Null while the dialog is closed. */
export const shareRequest = shallowRef<ShareRequest | null>(null)

export function openShareDialog(request: ShareRequest) {
  shareRequest.value = request
}
