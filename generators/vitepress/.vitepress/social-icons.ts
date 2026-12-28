/** Icon names from https://simpleicons.org by website. */
const ICONS: Record<string, string> = {
  'bsky.app': 'bluesky',
  'discord.com': 'discord',
  'discord.gg': 'discord',
  'facebook.com': 'facebook',
  'github.com': 'github',
  'gitlab.com': 'gitlab',
  'instagram.com': 'instagram',
  'ko-fi.com': 'kofi',
  'linkedin.com': 'linkedin',
  'modrinth.com': 'modrinth',
  'npmjs.com': 'npm',
  'patreon.com': 'patreon',
  'reddit.com': 'reddit',
  'spigotmc.org': 'spigotmc',
  'twitch.tv': 'twitch',
  'x.com': 'x',
  'youtube.com': 'youtube',
}

const LINK_ICON =
  '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7"/></svg>'

/** Defaults to a link icon. */
export function findSocialIcon(address: string): string | { svg: string } {
  const host = new URL(address).hostname.replace(/^www\./, '')
  return ICONS[host] ?? { svg: LINK_ICON }
}
