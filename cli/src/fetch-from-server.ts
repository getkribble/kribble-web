import { COMMAND } from './product'
import type { Login } from './profiles'

/** Like fetch, but errors name the server. Node only says "fetch failed". */
export async function fetchFromServer(url: string | URL, request?: RequestInit) {
  try {
    return await fetch(url, request)
  } catch (error) {
    throw new Error(`can't reach ${new URL(url).host}`, { cause: error })
  }
}

/** `path` starts with a slash. */
export async function fetchWithLogin({ server, token }: Login, path: string, request: RequestInit = {}) {
  const headers = { ...request.headers, Authorization: `Bearer ${token}` }
  const response = await fetchFromServer(server + path, { ...request, headers })
  if (response.status !== 401) return response
  throw new Error(`the access token doesn't work anymore; run: ${COMMAND} login <profile>`)
}
