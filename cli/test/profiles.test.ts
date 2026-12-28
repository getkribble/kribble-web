import { beforeEach, expect, onTestFinished, test, vi } from 'vitest'
import {
  findLogin,
  findLoginForServer,
  getServerAddress,
  getServerOfProfile,
  listProfiles,
  login,
  logout,
  useProfile,
} from '../src/profiles'
import { createTempFolder } from './temp-folder'
import { PretendServer, TOKEN } from './pretend-server'

const WORK = { name: 'work', server: 'https://work.example.com', token: 'work token' }
const WORK_ADMIN = { name: 'work-admin', server: 'https://work.example.com', token: 'admin token' }
const HOME = { name: 'home', server: 'https://home.example.com', token: 'home token' }

async function useHomeFolder(files: Record<string, string>) {
  const home = await createTempFolder(files)
  vi.stubEnv('HOME', home)
  vi.stubEnv('USERPROFILE', home) // Windows
}

beforeEach(async () => {
  await useHomeFolder({
    '.kribble/profiles.json': JSON.stringify({ current: 'home', profiles: [WORK, WORK_ADMIN, HOME] }),
  })
  vi.stubEnv('KRIBBLE_SERVER', '')
  vi.stubEnv('KRIBBLE_TOKEN', '')
})

async function startServer() {
  const server = new PretendServer()
  onTestFinished(() => server.stop())
  return server.start()
}

test('commands use the current profile, or the named one', async () => {
  expect(await findLogin()).toEqual(HOME)
  expect(await findLogin('work')).toEqual(WORK)
  await expect(findLogin('wrok')).rejects.toThrow('there is no profile wrok; you have: work, work-admin, home')

  expect(await useProfile('work')).toBe(WORK.server)
  expect(await findLogin()).toEqual(WORK)
  await expect(useProfile('wrok')).rejects.toThrow('no profile wrok')
})

test('a pulled folder uses the profile for its server', async () => {
  expect(await findLoginForServer(HOME.server)).toEqual(HOME)
  await expect(findLoginForServer(WORK.server)).rejects.toThrow('--profile work|work-admin')
  expect(await findLoginForServer(WORK.server, 'work')).toEqual(WORK)
  await useProfile('work-admin')
  expect(await findLoginForServer(WORK.server)).toEqual(WORK_ADMIN)
  expect(await findLoginForServer(HOME.server)).toEqual(HOME)

  await expect(findLoginForServer(HOME.server, 'work')).rejects.toThrow(`the login is for ${WORK.server}`)
  await expect(findLoginForServer('https://new.example.com')).rejects.toThrow('kribble login <profile> https://new')
})

test('login adds a profile and makes it the current one', async () => {
  const server = await startServer()
  expect(await login({ name: 'local', server, token: TOKEN })).toEqual({ userName: 'Anna', hasBlocks: false })
  expect(await findLogin()).toEqual({ name: 'local', server, token: TOKEN })
  expect((await listProfiles()).map(({ name }) => name)).toEqual(['work', 'work-admin', 'home', 'local'])
  expect((await listProfiles()).filter(({ isCurrent }) => isCurrent)).toEqual([{ name: 'local', server, isCurrent: true }])
})

test('login replaces the profile of the same name', async () => {
  const server = await startServer()
  await login({ name: 'work', server, token: TOKEN })
  expect(await findLogin('work')).toEqual({ name: 'work', server, token: TOKEN })
  expect(await listProfiles()).toHaveLength(3)
  expect(await getServerOfProfile('work')).toBe(server)
  await expect(getServerOfProfile('new')).rejects.toThrow('kribble login new <server>')
})

test('login saves nothing that the server refuses', async () => {
  const server = await startServer()
  await expect(login({ name: 'local', server, token: 'a wrong token' })).rejects.toThrow("doesn't accept")
  await expect(login({ name: 'local', server: 'http://127.0.0.1:1', token: TOKEN })).rejects.toThrow("can't reach 127.0.0.1:1")
  await expect(findLogin('local')).rejects.toThrow('no profile local')
})

test('logout removes a profile, and never picks one of several others', async () => {
  expect(await logout('home')).toBe(HOME.server)
  await expect(findLogin()).rejects.toThrow('profile use work|work-admin')
  await useProfile('work')
  await logout('work')
  expect(await findLogin()).toEqual(WORK_ADMIN)
  await logout('work-admin')
  await expect(findLogin()).rejects.toThrow("you aren't signed in")
  await expect(logout('work')).rejects.toThrow('no profile work')
})

test('a computer without profiles', async () => {
  await useHomeFolder({})
  expect(await listProfiles()).toEqual([])
  await expect(findLogin()).rejects.toThrow('kribble login <profile> <server>')
})

test('the environment replaces the current profile, but not a named one', async () => {
  vi.stubEnv('KRIBBLE_TOKEN', 'from the environment')
  await expect(findLogin()).rejects.toThrow('set both KRIBBLE_SERVER and KRIBBLE_TOKEN')
  vi.stubEnv('KRIBBLE_SERVER', 'https://build.example.com/')
  expect(await findLogin()).toEqual({ server: 'https://build.example.com', token: 'from the environment' })
  expect(await findLogin('work')).toEqual(WORK)
  await expect(findLoginForServer(WORK.server)).rejects.toThrow('the login is for https://build.example.com')
})

test('the address of a server can be written in several ways', () => {
  expect(getServerAddress(WORK.server + '/')).toBe(WORK.server)
  expect(getServerAddress(WORK.server + '/account')).toBe(WORK.server)
  expect(() => getServerAddress('work.example.com')).toThrow('https://')
})
