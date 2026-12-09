import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { AuthProvider, useAuth } from './AuthContext';

vi.mock('../api/auth', () => ({
  login: vi.fn(),
  register: vi.fn(),
  logout: vi.fn(),
}));
vi.mock('../api/users', () => ({
  getMe: vi.fn(),
}));

import { login as apiLogin, logout as apiLogout } from '../api/auth';
import { getMe } from '../api/users';

const ALICE = {
  userId: 'u1', email: 'a@x.io', displayName: 'Alice', userCode: 'AB12', createdAt: '2026-01-01T00:00:00Z',
};

function Probe() {
  const { user, loading, login, logout } = useAuth();
  return (
    <div>
      <span data-testid="loading">{String(loading)}</span>
      <span data-testid="user">{user ? user.displayName : 'none'}</span>
      <button onClick={() => login('a@x.io', 'pw')}>login</button>
      <button onClick={logout}>logout</button>
    </div>
  );
}

beforeEach(() => {
  localStorage.clear();
  vi.mocked(apiLogin).mockReset();
  vi.mocked(apiLogout).mockReset();
  vi.mocked(getMe).mockReset();
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('AuthProvider', () => {
  it('starts with no user and loading=false when there is no session cookie', async () => {
    vi.mocked(getMe).mockRejectedValue(new Error('401'));

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>,
    );
    await waitFor(() => expect(screen.getByTestId('loading').textContent).toBe('false'));
    expect(screen.getByTestId('user').textContent).toBe('none');
    expect(getMe).toHaveBeenCalledTimes(1);
  });

  it('restores the user on mount when the session cookie is valid', async () => {
    vi.mocked(getMe).mockResolvedValue(ALICE);

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>,
    );

    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('Alice'));
    expect(screen.getByTestId('loading').textContent).toBe('false');
  });

  it('hydrates the user on login without storing the token client-side', async () => {
    vi.mocked(getMe).mockRejectedValueOnce(new Error('401')).mockResolvedValue(ALICE);
    vi.mocked(apiLogin).mockResolvedValue({
      token: 'tok-1', userId: 'u1', email: 'a@x.io', displayName: 'Alice', userCode: 'AB12',
    });

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>,
    );
    await waitFor(() => expect(screen.getByTestId('loading').textContent).toBe('false'));

    screen.getByText('login').click();

    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('Alice'));
    expect(localStorage.length).toBe(0);
  });

  it('calls the logout endpoint and clears the user on logout', async () => {
    vi.mocked(getMe).mockResolvedValue(ALICE);
    vi.mocked(apiLogout).mockResolvedValue(undefined);

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>,
    );
    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('Alice'));

    screen.getByText('logout').click();

    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('none'));
    expect(apiLogout).toHaveBeenCalledTimes(1);
  });

  it('still clears the user locally when the logout call fails', async () => {
    vi.mocked(getMe).mockResolvedValue(ALICE);
    vi.mocked(apiLogout).mockRejectedValue(new Error('network down'));

    render(
      <AuthProvider>
        <Probe />
      </AuthProvider>,
    );
    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('Alice'));

    screen.getByText('logout').click();

    await waitFor(() => expect(screen.getByTestId('user').textContent).toBe('none'));
  });
});
