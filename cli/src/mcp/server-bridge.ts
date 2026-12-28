import type { Readable, Writable } from 'node:stream'
import { fetchWithLogin } from '../fetch-from-server'
import { findLogin } from '../profiles'
import { readLines } from '../read-lines'

interface Message {
  /** Not set for a notification. */
  id?: number | string | null
  method: string
  params?: { name?: string; _meta?: Record<string, unknown> }
}

interface Answer {
  id?: number | string | null
  result?: { protocolVersion?: string }
}

const VERSION_KEY = 'io.modelcontextprotocol/protocolVersion'
const INTERNAL_ERROR = -32603

/**
 * An MCP server for an app on this computer. It passes the app's messages on to the MCP server of Kribble, until the
 * input closes: https://modelcontextprotocol.io/specification
 */
export async function serveBridge(input: Readable, output: Writable, profileName?: string) {
  const bridge = new ServerBridge(output, profileName)
  for await (const line of readLines(input)) {
    // Without waiting, so that a slow call doesn't delay the next.
    if (line.trim() !== '') void bridge.passOn(line)
  }
}

class ServerBridge {
  private readonly output: Writable
  private readonly profileName: string | undefined
  /** The version that the app and the server agreed on. Newer apps name it in each message instead. */
  private protocolVersion: string | undefined

  constructor(output: Writable, profileName?: string) {
    this.output = output
    this.profileName = profileName
  }

  async passOn(line: string) {
    let message: Message | undefined
    try {
      message = JSON.parse(line) as Message
      for (const answer of await this.send(message)) {
        this.protocolVersion = answer.result?.protocolVersion ?? this.protocolVersion
        this.write({ ...answer, id: answer.id ?? message.id })
      }
    } catch (error) {
      const isNotification = message !== undefined && message.id === undefined
      if (!isNotification) this.write(createErrorAnswer(message, (error as Error).message))
    }
  }

  /** Finds the login for each message, so that apps follow `kribble login` and `kribble profile use` right away. */
  private async send(message: Message) {
    const login = await findLogin(this.profileName)
    const response = await fetchWithLogin(login, '/mcp', {
      method: 'POST',
      headers: this.createHeaders(message),
      body: JSON.stringify(message),
    })
    const text = await response.text()
    const answers = parseAnswers(text, response.headers.get('Content-Type') ?? '')
    if (answers.length === 0 && !response.ok) {
      throw new Error(`${login.server} returned ${response.status} ${response.statusText}`)
    }
    return answers
  }

  private createHeaders({ method, params }: Message) {
    const headers: Record<string, string> = {
      'Content-Type': 'application/json',
      Accept: 'application/json, text/event-stream',
      'Mcp-Method': method,
    }
    const version = params?._meta?.[VERSION_KEY] ?? this.protocolVersion
    if (typeof version === 'string') headers['MCP-Protocol-Version'] = version
    if (method === 'tools/call' && params?.name) headers['Mcp-Name'] = params.name
    return headers
  }

  private write(answer: object) {
    this.output.write(JSON.stringify(answer) + '\n')
  }
}

/** An error page of a proxy in front of the server has no answers. */
function parseAnswers(text: string, contentType: string) {
  if (contentType.startsWith('application/json')) return [JSON.parse(text) as Answer]
  if (!contentType.startsWith('text/event-stream')) return []
  const data = text.split('\n').filter((line) => line.startsWith('data:'))
  return data.map((line) => JSON.parse(line.slice('data:'.length)) as Answer)
}

/** The agent only sees the error of a tool when it is the tool's result. */
function createErrorAnswer(message: Message | undefined, text: string) {
  const answer = { jsonrpc: '2.0', id: message?.id ?? null }
  if (message?.method !== 'tools/call') return { ...answer, error: { code: INTERNAL_ERROR, message: text } }
  return { ...answer, result: { content: [{ type: 'text', text }], isError: true } }
}
