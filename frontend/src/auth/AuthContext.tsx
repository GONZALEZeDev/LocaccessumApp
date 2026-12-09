import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { getMe, type UserResponse } from '../api/users';
import { login as apiLogin, register as apiRegister, logout as apiLogout } from '../api/auth';
import { onUnauthorized } from '../api/client';

interface AuthContextValue {
  user: UserResponse | null;
  loading: boolean;
  login: (email: string, password: string) => Promise<void>;
  register: (email: string, password: string, displayName: string) => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserResponse | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    // Any 401 from any apiFetch call, at any point in the session — not just during
    // this initial hydration — drops the user, which sends ProtectedRoute back to /login.
    const unsubscribe = onUnauthorized(() => setUser(null));

    // The session lives in an httpOnly cookie JS cannot see, so always ask the server:
    // the cookie (if any) rides along, and a missing/expired one just makes getMe() reject.
    getMe()
      .then(setUser)
      .catch(() => setUser(null))
      .finally(() => setLoading(false));

    return unsubscribe;
  }, []);

  async function login(email: string, password: string) {
    // The server sets the auth cookie on this response; nothing to store client-side.
    await apiLogin(email, password);
    setUser(await getMe());
  }

  async function register(email: string, password: string, displayName: string) {
    await apiRegister(email, password, displayName);
    setUser(await getMe());
  }

  async function logout() {
    // Log out locally even if the server call fails (network down, already-expired cookie).
    await apiLogout().catch(() => {});
    setUser(null);
  }

  return <AuthContext.Provider value={{ user, loading, login, register, logout }}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within an AuthProvider');
  return ctx;
}
