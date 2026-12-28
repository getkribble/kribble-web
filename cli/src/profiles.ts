import { fetchFromServer } from './fetch-from-server'
import { readFileIfExists, writeFileInFolders } from './files'
import { getHomePath } from './home-folder'
import { COMMAND, getEnvironmentVariable } from './product'

export interface Login {
  server: string
  token: string
}

export interface Profile extends Login {
  name: string
}

/** The content of profiles.json in the user's home folder. */
interface SavedProfiles {
  /** The name of the profile that commands use. Undefined when the user has to choose one. */
  current?: string
  profiles: Profile[]
}

const SERVER_VARIABLE = getEnvironmentVariable('SERVER')
const TOKEN_VARIABLE = getEnvironmentVariable('TOKEN')

/** The address of a server, from input that can end in a slash or be the address of a page. */
export function getServerAddress(text: string) {
  if (!/^https?:\/\//.test(text) || !URL.canParse(text)) {
    throw new Error(`"${text}" isn't a valid server address; use a URL such as https://kribble.example.com`)
  }
  return new URL(text).origin
}

/** The login of the named profile. Without a name, the one in the environment, or else the current profile. */
export async function findLogin(profileName?: string): Promise<Login> {
  const environmentLogin = readEnvironmentLogin()
  if (environmentLogin && profileName === undefined) return environmentLogin

  const { current, profiles } = await readProfiles()
  if (profiles.length === 0) throw new Error(`you aren't signed in; run: ${COMMAND} login <profile> <server>`)
  const name = profileName ?? current
  if (name === undefined) throw new Error(`choose a profile: ${COMMAND} profile use ${joinNames(profiles, '|')}`)
  return getProfile(profiles, name)
}

/** The login for a folder that was pulled from `server`, whichever profile is the current one. */
export async function findLoginForServer(server: string, profileName?: string): Promise<Login> {
  if (profileName !== undefined || readEnvironmentLogin()) {
    const login = await findLogin(profileName)
    // A token must not reach another server only because a folder names it.
    if (login.server !== server) throw new Error(`this folder was pulled from ${server}, but the login is for ${login.server}`)
    return login
  }

  const { current, profiles } = await readProfiles()
  const matches = profiles.filter((profile) => profile.server === server)
  const match = matches.length === 1 ? matches[0] : matches.find(({ name }) => name === current)
  if (match) return match
  if (matches.length === 0) throw new Error(`this folder was pulled from ${server}; run: ${COMMAND} login <profile> ${server}`)
  throw new Error(`several profiles are for ${server}; add --profile ${joinNames(matches, '|')}`)
}

export async function listProfiles() {
  const { current, profiles } = await readProfiles()
  return profiles.map(({ name, server }) => ({ name, server, isCurrent: name === current }))
}

export async function useProfile(name: string) {
  const { profiles } = await readProfiles()
  const { server } = getProfile(profiles, name)
  await writeProfiles({ current: name, profiles })
  return server
}

/** The server of a profile, to sign in to it again. */
export async function getServerOfProfile(name: string) {
  const { profiles } = await readProfiles()
  const profile = profiles.find((profile) => profile.name === name)
  if (!profile) throw new Error(`the profile ${name} is new, so it needs a server: ${COMMAND} login ${name} <server>`)
  return profile.server
}

/**
 * Saves a profile when its server accepts the token, and makes it the current one. Returns whose token it is, and
 * whether the server has custom blocks.
 */
export async function login({ name, server, token }: Profile) {
  const response = await fetchFromServer(server + '/api/me', { headers: { Authorization: `Bearer ${token}` } })
  if (!response.ok) throw new Error(`${server} returned ${response.status} ${response.statusText}`)
  const { user, blocks } = (await response.json()) as { user: { name: string } | null; blocks: unknown[] }
  if (!user) throw new Error(`${server} doesn't accept this access token`)

  const otherProfiles = (await readProfiles()).profiles.filter((profile) => profile.name !== name)
  await writeProfiles({ current: name, profiles: [...otherProfiles, { name, server, token }] })
  return { userName: user.name, hasBlocks: blocks.length > 0 }
}

/** Removes a profile, and returns its server. When only one is left, that becomes the current one. */
export async function logout(name: string) {
  const { current, profiles } = await readProfiles()
  const { server } = getProfile(profiles, name)
  const otherProfiles = profiles.filter((profile) => profile.name !== name)
  const next = otherProfiles.length === 1 ? otherProfiles[0]!.name : undefined
  await writeProfiles({ current: current === name ? next : current, profiles: otherProfiles })
  return server
}

/** For build servers and scripts. The two variables belong together, so that the token goes only to its server. */
function readEnvironmentLogin(): Login | undefined {
  const { [SERVER_VARIABLE]: server, [TOKEN_VARIABLE]: token } = process.env
  if (!server && !token) return undefined
  if (!server || !token) throw new Error(`set both ${SERVER_VARIABLE} and ${TOKEN_VARIABLE}, or none of them`)
  return { server: getServerAddress(server), token }
}

function getProfile(profiles: Profile[], name: string) {
  const profile = profiles.find((profile) => profile.name === name)
  if (!profile) throw new Error(`there is no profile ${name}; you have: ${joinNames(profiles, ', ') || 'none'}`)
  return profile
}

function joinNames(profiles: Profile[], separator: string) {
  return profiles.map(({ name }) => name).join(separator)
}

async function readProfiles(): Promise<SavedProfiles> {
  const text = await readFileIfExists(getProfilesFile())
  return text === undefined ? { profiles: [] } : (JSON.parse(text) as SavedProfiles)
}

async function writeProfiles(saved: SavedProfiles) {
  const onlyForOwner = 0o600
  await writeFileInFolders(getProfilesFile(), JSON.stringify(saved, null, 2), onlyForOwner)
}

function getProfilesFile() {
  return getHomePath('profiles.json')
}
