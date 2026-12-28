import { SpaceApi } from './api'
import { findLogin } from '../profiles'
import type { Report } from './pull'
import { cleanPath, isIn } from './space-path'

/** Reports the folders and pages directly in a folder of a space. The folder is empty for the space itself. */
export async function list(space: string, folder: string, report: Report, profileName?: string) {
  const cleanFolder = cleanPath(folder)
  const api = new SpaceApi(await findLogin(profileName), space)
  const pages = (await api.listPages()).filter(({ path }) => cleanFolder === '' || isIn(path, cleanFolder))
  if (cleanFolder !== '' && pages.length === 0) throw new Error(`the space has no folder ${cleanFolder}`)

  const pageCounts = new Map<string, number>()
  for (const { path } of pages) {
    const subfolder = findSubfolder(path, cleanFolder)
    if (subfolder) pageCounts.set(subfolder, (pageCounts.get(subfolder) ?? 0) + 1)
  }
  for (const [path, count] of pageCounts) report(`${path}/  (${count === 1 ? '1 page' : `${count} pages`})`)
  for (const { path, title } of pages) {
    if (!findSubfolder(path, cleanFolder)) report(`${path}  ${title}`)
  }
}

/** The folder in `folder` that has the page. Undefined for a page directly in `folder`. */
function findSubfolder(pagePath: string, folder: string) {
  const start = folder === '' ? 0 : folder.length + 1
  const end = pagePath.indexOf('/', start)
  return end < 0 ? undefined : pagePath.slice(0, end)
}
