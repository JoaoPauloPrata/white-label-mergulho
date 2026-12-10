import { messages } from "@/messages/pt-BR"
import { apiBaseUrl } from "./config"

/** Failure as returned by the API (ProblemDetails with the `code` extension) or a network failure. */
export type ApiError = {
  /** HTTP status; 0 when the request never reached the API. */
  status: number
  /** Error code from the backend catalog (e.g. `Tenant.NotFound`). */
  code: string
  /** PT-BR message, ready to show. */
  title: string
  /** Validation errors by field (camelCase), when status is 400. */
  fieldErrors: Record<string, string[]>
}

export type ApiResult<T> =
  { ok: true; data: T } | { ok: false; error: ApiError }

/** Supplies the session token. The session mechanism itself arrives with task 005. */
export type AccessTokenProvider = () => string | null | Promise<string | null>

type ApiClientOptions = {
  baseUrl?: () => string
  getAccessToken?: AccessTokenProvider
  /** Headers sent on every request (e.g. the forwarded host on the server). */
  getDefaultHeaders?: () => HeadersInit | Promise<HeadersInit>
}

type RequestOptions = {
  signal?: AbortSignal
  headers?: HeadersInit
}

type ProblemDetails = {
  status?: number
  title?: string
  code?: string
  errors?: Record<string, string[]>
}

export const NETWORK_ERROR_CODE = "Network.Unavailable"
export const UNEXPECTED_ERROR_CODE = "General.Unexpected"

export function createApiClient({
  baseUrl = apiBaseUrl,
  getAccessToken = () => null,
  getDefaultHeaders = () => ({}),
}: ApiClientOptions = {}) {
  async function request<T>(
    method: string,
    path: string,
    body: unknown,
    options: RequestOptions = {},
  ): Promise<ApiResult<T>> {
    const headers = new Headers(await getDefaultHeaders())
    new Headers(options.headers).forEach((value, key) =>
      headers.set(key, value),
    )
    headers.set("Accept", "application/json")
    if (body !== undefined) headers.set("Content-Type", "application/json")

    const token = await getAccessToken()
    if (token) headers.set("Authorization", `Bearer ${token}`)

    let response: Response
    try {
      response = await fetch(`${baseUrl()}${path}`, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
        signal: options.signal,
      })
    } catch (error) {
      if (error instanceof DOMException && error.name === "AbortError")
        throw error
      return failure(0, NETWORK_ERROR_CODE, messages.errors.network)
    }

    const payload = await readJson(response)

    if (response.ok) return { ok: true, data: payload as T }

    const problem = (payload ?? {}) as ProblemDetails
    return failure(
      response.status,
      problem.code ?? UNEXPECTED_ERROR_CODE,
      problem.title ?? messages.errors.unexpected,
      problem.errors,
    )
  }

  return {
    get: <T>(path: string, options?: RequestOptions) =>
      request<T>("GET", path, undefined, options),
    post: <T>(path: string, body?: unknown, options?: RequestOptions) =>
      request<T>("POST", path, body, options),
    put: <T>(path: string, body?: unknown, options?: RequestOptions) =>
      request<T>("PUT", path, body, options),
    patch: <T>(path: string, body?: unknown, options?: RequestOptions) =>
      request<T>("PATCH", path, body, options),
    delete: <T>(path: string, options?: RequestOptions) =>
      request<T>("DELETE", path, undefined, options),
  }
}

export type ApiClient = ReturnType<typeof createApiClient>

function failure(
  status: number,
  code: string,
  title: string,
  fieldErrors: Record<string, string[]> = {},
): ApiResult<never> {
  return { ok: false, error: { status, code, title, fieldErrors } }
}

// Some endpoints (e.g. /health, 204 responses) do not return JSON.
async function readJson(response: Response): Promise<unknown> {
  const contentType = response.headers.get("Content-Type") ?? ""
  if (!contentType.includes("json")) return undefined

  try {
    return await response.json()
  } catch {
    return undefined
  }
}
