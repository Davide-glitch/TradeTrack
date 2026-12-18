// HTTP client for the TradeTrack ASP.NET Core API (server/TradeTrack.Api).
// Every request carries the user's JWT; server errors arrive as { "error": "message" }.

export class ApiRequestError extends Error {
  /** status 0 = the server could not be reached. */
  constructor(message: string, readonly status: number, readonly retryAt = 0) { super(message); }
}

export function apiOrigin(value: string | undefined): string {
  let url: URL;
  try { url = new URL(value || 'http://localhost:5080'); } catch { throw new Error('EXPO_PUBLIC_API_URL is not a valid URL.'); }
  if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password || url.search || url.hash || url.pathname !== '/') {
    throw new Error('EXPO_PUBLIC_API_URL must be an http(s) server address without a path, e.g. http://localhost:5080');
  }
  return url.origin;
}

/**
 * On a phone that loaded the app from the laptop's Expo dev server (Expo Go), "localhost" would be the phone itself.
 * The API then runs on the laptop that served the app; Expo reports that host as e.g. "192.168.0.74:8081".
 * On the web, in installed builds (no dev server host) and for non-local addresses, the configured address is kept.
 */
export function resolveApiOrigin(configured: string | undefined, platform: string, devServerHost: string | null | undefined): string {
  const origin = apiOrigin(configured);
  const local = /^(https?):\/\/(?:localhost|127\.0\.0\.1)(:\d+)?$/.exec(origin);
  const host = devServerHost?.trim().replace(/:\d+$/, '');
  if (platform === 'web' || !local || !host || !/^[A-Za-z0-9.-]+$/.test(host)) return origin;
  return `${local[1]}://${host}${local[2] ?? ''}`;
}

const config: { baseUrl: string; fetcher: typeof fetch; token: string | null; onUnauthorized: (() => void) | null } = {
  baseUrl: apiOrigin(process.env.EXPO_PUBLIC_API_URL),
  fetcher: (...args) => fetch(...args),
  token: null,
  onUnauthorized: null,
};

/** The server address in use (shown on the login screen, used for gold history). */
export function apiBaseUrl() { return config.baseUrl; }
/** Tests replace the server address and the network. */
export function configureApi(options: { baseUrl?: string; fetcher?: typeof fetch }) {
  if (options.baseUrl) config.baseUrl = apiOrigin(options.baseUrl);
  if (options.fetcher) config.fetcher = options.fetcher;
}
export function setAuthToken(token: string | null) { config.token = token; }
export function hasAuthToken() { return config.token !== null; }
/** Called when the server rejects the token (expired / invalid): the app returns to the login screen. */
export function setUnauthorizedHandler(handler: (() => void) | null) { config.onUnauthorized = handler; }

function retryDeadline(header: string | null, now: number): number {
  if (header && /^\d+$/.test(header.trim())) return now + Math.max(1, Number(header)) * 1000;
  const date = header ? Date.parse(header) : NaN;
  return Number.isFinite(date) && date > now ? date : now + 60000;
}

export async function apiRequest<T>(method: 'GET' | 'POST' | 'PUT' | 'DELETE', path: string, body?: unknown,
  options: { signal?: AbortSignal } = {}): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (config.token) headers.Authorization = `Bearer ${config.token}`;
  let response: Response;
  try {
    response = await config.fetcher(config.baseUrl + path, {
      method, headers, body: body === undefined ? undefined : JSON.stringify(body),
      signal: options.signal, credentials: 'omit', cache: 'no-store',
    });
  } catch (error) {
    if (options.signal?.aborted) throw error;
    throw new ApiRequestError(`Cannot reach the TradeTrack server at ${config.baseUrl}. Check that it is running and try again.`, 0);
  }
  if (response.status === 204) return undefined as T;
  let payload: unknown = null;
  try { payload = await response.json(); } catch { payload = null; }
  if (!response.ok) {
    if (response.status === 401 && config.token) config.onUnauthorized?.();
    const message = payload && typeof payload === 'object' && typeof (payload as { error?: unknown }).error === 'string'
      ? (payload as { error: string }).error : `Server error (HTTP ${response.status}). Try again.`;
    throw new ApiRequestError(message, response.status,
      response.status === 429 ? retryDeadline(response.headers.get('Retry-After'), Date.now()) : 0);
  }
  return payload as T;
}
