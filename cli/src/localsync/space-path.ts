/** Accepts what a shell completes on Windows, such as guides\api\. */
export function cleanPath(path: string) {
  return path.replaceAll('\\', '/').replace(/^\/+|\/+$/g, '')
}

/** True for the path itself and for everything in it. */
export function isIn(path: string, pageOrFolder: string) {
  return path === pageOrFolder || path.startsWith(pageOrFolder + '/')
}
