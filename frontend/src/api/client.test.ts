import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { apiFetch, ApiError } from './client';

function clearXsrfCookie() {
  document.cookie = 'XSRF-TOKEN=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/';
}

beforeEach(() => {
  clearXsrfCookie();
});

afterEach(() => {
  vi.unstubAllGlobals();
  clearXsrfCookie();
});

describe('apiFetch', () => {
  it('includes credentials on every request', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await apiFetch('/api/whatever');

    expect(fetchMock.mock.calls[0][1].credentials).toBe('include');
  });

  it('never sends an Authorization header', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await apiFetch('/api/whatever', { method: 'POST' });

    expect(fetchMock.mock.calls[0][1].headers.Authorization).toBeUndefined();
  });

  it('attaches X-XSRF-TOKEN on a POST when the cookie is present', async () => {
    document.cookie = 'XSRF-TOKEN=abc123; path=/';
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await apiFetch('/api/whatever', { method: 'POST' });

    expect(fetchMock.mock.calls[0][1].headers['X-XSRF-TOKEN']).toBe('abc123');
  });

  it('does not attach X-XSRF-TOKEN on a GET', async () => {
    document.cookie = 'XSRF-TOKEN=abc123; path=/';
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await apiFetch('/api/whatever');

    expect(fetchMock.mock.calls[0][1].headers['X-XSRF-TOKEN']).toBeUndefined();
  });

  it('keeps credentials on the retry attempt of a GET', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await apiFetch('/api/whatever');

    expect(fetchMock).toHaveBeenCalledTimes(2);
    const [, retryOptions] = fetchMock.mock.calls[1];
    expect(retryOptions.credentials).toBe('include');
  });

  it('does not retry a POST that fails, so a request the server may have processed is never resent', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/whatever', { method: 'POST' })).rejects.toBeInstanceOf(ApiError);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('does not retry a timed-out DELETE', async () => {
    const fetchMock = vi.fn(
      (_url: string, init?: RequestInit) =>
        new Promise<Response>((_resolve, reject) => {
          init?.signal?.addEventListener('abort', () => {
            reject(new DOMException('The operation was aborted.', 'AbortError'));
          });
        }),
    );
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/whatever', { method: 'DELETE', timeoutMs: 20 })).rejects.toBeInstanceOf(ApiError);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('returns undefined for a 204 No Content response', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 204, text: async () => '' });
    vi.stubGlobal('fetch', fetchMock);

    const result = await apiFetch('/api/whatever', { method: 'DELETE' });

    expect(result).toBeUndefined();
  });

  it('throws an ApiError using the "detail" field when present', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: false,
      status: 404,
      json: async () => ({ title: 'Not Found', status: 404, detail: 'Inventory not found.', code: 'INVENTORY_NOT_FOUND' }),
    });
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/inventories/x')).rejects.toMatchObject({
      message: 'Inventory not found.',
      status: 404,
      code: 'INVENTORY_NOT_FOUND',
    });
  });

  it('throws an ApiError using the first validation "errors" message when there is no "detail"', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: false,
      status: 400,
      json: async () => ({
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: { Email: ['The Email field is not a valid e-mail address.'] },
      }),
    });
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/auth/register')).rejects.toMatchObject({
      message: 'The Email field is not a valid e-mail address.',
      status: 400,
    });
  });

  it('falls back to a generic message when the response has no JSON body (e.g. bare 401)', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: false,
      status: 401,
      json: async () => {
        throw new Error('no body');
      },
    });
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/users/me')).rejects.toBeInstanceOf(ApiError);
  });

  it('aborts and throws after the request takes too long', async () => {
    // Mimic real fetch: the returned promise never settles on its own, but rejects
    // once the AbortController tied to the timeout fires its abort signal.
    const fetchMock = vi.fn(
      (_url: string, init?: RequestInit) =>
        new Promise<Response>((_resolve, reject) => {
          init?.signal?.addEventListener('abort', () => {
            reject(new DOMException('The operation was aborted.', 'AbortError'));
          });
        }),
    );
    vi.stubGlobal('fetch', fetchMock);

    await expect(apiFetch('/api/whatever', { timeoutMs: 20 })).rejects.toBeInstanceOf(ApiError);
    // One initial attempt plus one retry, each aborted after the short timeout.
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('retries once on a network failure then succeeds', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce({ ok: true, status: 200, text: async () => '{"ok":true}' });
    vi.stubGlobal('fetch', fetchMock);

    const result = await apiFetch('/api/whatever');

    expect(result).toEqual({ ok: true });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });
});
