const HTTP_NOT_FOUND = 404
const HTTP_CONFLICT = 409

/** The server refused a request. The message is written for users. */
export class ApiError extends Error {
  constructor(readonly status: number, message: string) {
    super(message)
  }
}

export function isNotFound(error: unknown) {
  return error instanceof ApiError && error.status === HTTP_NOT_FOUND
}

/** True when a save or move was refused because of another user's change. */
export function isConflict(error: unknown) {
  return error instanceof ApiError && error.status === HTTP_CONFLICT
}

export function getErrorMessage(error: unknown) {
  return error instanceof Error ? error.message : String(error)
}
