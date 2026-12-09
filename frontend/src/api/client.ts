const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:8080';

// The JWT itself lives in an httpOnly `access_token` cookie the browser sends automatically
// (credentials: 'include'); only the non-httpOnly XSRF-TOKEN cookie is readable here.
function readCookie(name: string): string | null {
  const match = document.cookie.match(new RegExp(`(?:^|; )${name}=([^;]*)`));
  return match ? decodeURIComponent(match[1]) : null;
}

type UnauthorizedListener = () => void;
const unauthorizedListeners = new Set<UnauthorizedListener>();

/** Register a callback invoked whenever any apiFetch call gets a 401. Returns an unsubscribe function. */
export function onUnauthorized(listener: UnauthorizedListener): () => void {
  unauthorizedListeners.add(listener);
  return () => unauthorizedListeners.delete(listener);
}

function notifyUnauthorized(): void {
  unauthorizedListeners.forEach((listener) => listener());
}

export class ApiError extends Error {
  status: number;
  code?: string;
  constructor(status: number, message: string, code?: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
  }
}

const DEFAULT_TIMEOUT_MS = 10_000;

async function fetchOnce(url: string, init: RequestInit, timeoutMs: number): Promise<Response> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    return await fetch(url, { ...init, signal: controller.signal });
  } finally {
    clearTimeout(timer);
  }
}

export async function apiFetch<T>(
  path: string,
  options: RequestInit & { timeoutMs?: number } = {},
): Promise<T> {
  const { timeoutMs = DEFAULT_TIMEOUT_MS, ...requestOptions } = options;
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...(requestOptions.headers as Record<string, string> | undefined),
  };
  const method = (requestOptions.method ?? 'GET').toUpperCase();
  const isSafeMethod = method === 'GET' || method === 'HEAD';
  if (!isSafeMethod) {
    const csrfToken = readCookie('XSRF-TOKEN');
    if (csrfToken) headers['X-XSRF-TOKEN'] = csrfToken;
  }
  // Shared by the first attempt and the retry, so both carry the auth cookie.
  const init: RequestInit = { ...requestOptions, headers, credentials: 'include' };
  const url = `${API_BASE_URL}${path}`;

  let res: Response;
  try {
    res = await fetchOnce(url, init, timeoutMs);
  } catch {
    // A failure (especially a timeout) does not mean the server never processed the request, so
    // only safe methods are retried: resending a POST/PUT/PATCH/DELETE could duplicate its effect.
    if (!isSafeMethod) {
      throw new ApiError(0, 'Impossible de contacter le serveur. Vérifiez votre connexion.');
    }
    try {
      await new Promise((r) => setTimeout(r, 300));
      res = await fetchOnce(url, init, timeoutMs);
    } catch {
      throw new ApiError(0, 'Impossible de contacter le serveur. Vérifiez votre connexion.');
    }
  }

  if (res.status === 204) {
    return undefined as T;
  }

  if (!res.ok) {
    if (res.status === 401) {
      notifyUnauthorized();
    }

    let message = `Une erreur est survenue (${res.status}).`;
    let code: string | undefined;
    if (res.status >= 500) {
      // Never surface a 5xx body verbatim, even if it happens to be JSON — always generic.
      throw new ApiError(res.status, message, code);
    }
    try {
      const body = await res.json();
      if (typeof body?.detail === 'string') {
        message = body.detail;
      } else if (body?.errors && typeof body.errors === 'object') {
        const firstField = Object.keys(body.errors)[0];
        const firstMessage = firstField ? body.errors[firstField]?.[0] : undefined;
        message = typeof firstMessage === 'string' ? firstMessage : (body.title ?? message);
      } else if (typeof body?.title === 'string') {
        message = body.title;
      }
      if (typeof body?.code === 'string') code = body.code;
    } catch {
      // No JSON body (e.g. bare 401/403 from the auth/policy layer) — keep the generic message.
    }
    throw new ApiError(res.status, message, code);
  }

  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}
