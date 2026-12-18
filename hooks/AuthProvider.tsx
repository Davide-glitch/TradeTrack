import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { ApiRequestError, apiRequest, setAuthToken, setUnauthorizedHandler } from '@/services/apiClient';
import { clearToken, loadToken, saveToken } from '@/services/tokenStorage';

export interface AuthUser { id: number; email: string; displayName: string }
interface AuthResponse { token: string; expiresAt: string; user: AuthUser }
type Status = 'loading' | 'signedOut' | 'signedIn';

interface AuthContextValue {
  status: Status;
  user: AuthUser | null;
  /** Shown on the login screen, e.g. "Cannot reach the TradeTrack server". */
  notice: string;
  login: (email: string, password: string) => Promise<void>;
  register: (email: string, password: string, displayName: string) => Promise<void>;
  logout: () => Promise<void>;
  retry: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

/** Keeps the signed-in user. The JWT is stored securely and sent with every API request. */
export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [status, setStatus] = useState<Status>('loading');
  const [user, setUser] = useState<AuthUser | null>(null);
  const [notice, setNotice] = useState('');

  const logout = useCallback(async () => {
    setAuthToken(null);
    setUser(null);
    setStatus('signedOut');
    await clearToken().catch(() => undefined);
  }, []);

  // Restore a saved session at startup by asking the server who the token belongs to.
  const restore = useCallback(async () => {
    setStatus('loading');
    setNotice('');
    const token = await loadToken().catch(() => null);
    if (!token) { setStatus('signedOut'); return; }
    setAuthToken(token);
    try {
      setUser(await apiRequest<AuthUser>('GET', '/api/auth/me'));
      setStatus('signedIn');
    } catch (error) {
      if (error instanceof ApiRequestError && error.status === 0) {
        setAuthToken(null);
        setNotice(error.message); // keep the saved token: the server may just be offline
        setStatus('signedOut');
      } else {
        await logout();
      }
    }
  }, [logout]);

  useEffect(() => {
    setUnauthorizedHandler(() => {
      setNotice('Your session expired. Please log in again.');
      void logout();
    });
    void restore();
    return () => setUnauthorizedHandler(null);
  }, [logout, restore]);

  const accept = useCallback(async (response: AuthResponse) => {
    setAuthToken(response.token);
    await saveToken(response.token).catch(() => undefined);
    setUser(response.user);
    setNotice('');
    setStatus('signedIn');
  }, []);

  const value = useMemo<AuthContextValue>(() => ({
    status, user, notice, logout, retry: restore,
    login: async (email, password) => accept(await apiRequest<AuthResponse>('POST', '/api/auth/login', { email, password })),
    register: async (email, password, displayName) =>
      accept(await apiRequest<AuthResponse>('POST', '/api/auth/register', { email, password, displayName })),
  }), [status, user, notice, logout, restore, accept]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const value = useContext(AuthContext);
  if (!value) throw new Error('AuthProvider is missing.');
  return value;
}
