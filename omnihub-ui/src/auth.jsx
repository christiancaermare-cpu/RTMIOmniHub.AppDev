import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import { AUTH, api, decodeJwt, getToken, setToken } from './api';

const USER_KEY = 'omnihub_user';
const AuthCtx = createContext(null);

function normalizeRole(raw) {
  const r = String(raw || '').toLowerCase().replace(/[^a-z]/g, '');
  if (r.includes('super')) return 'superadmin';
  if (r.includes('dispatch')) return 'dispatcher';
  if (r.includes('ticket')) return 'ticketing';
  return 'passenger';
}

function buildUser(token, flat = {}) {
  const claims = decodeJwt(token);
  const rawRole =
    flat.role ||
    flat.roleName ||
    claims.role ||
    claims['http://schemas.microsoft.com/ws/2008/06/identity/claims/role'] ||
    'passenger';

  const name =
    flat.username ||
    flat.fullName ||
    flat.name ||
    claims.unique_name ||
    claims.name ||
    claims['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name'] ||
    'User';

  return {
    name,
    role: normalizeRole(rawRole),
  };
}

export function AuthProvider({ children }) {
  const [user, setUser] = useState(() => {
    const token = getToken();
    if (!token) return null;
    try {
      const saved = JSON.parse(localStorage.getItem(USER_KEY) || 'null');
      return saved && saved.role ? saved : buildUser(token);
    } catch {
      return buildUser(token);
    }
  });

  const logout = useCallback(() => {
    setToken(null);
    localStorage.removeItem(USER_KEY);
    setUser(null);
  }, []);

  useEffect(() => {
    window.addEventListener('omnihub:unauthorized', logout);
    return () => window.removeEventListener('omnihub:unauthorized', logout);
  }, [logout]);

  const login = useCallback(async (id, password) => {
    const data = await api(AUTH.login, { method: 'POST', body: AUTH.loginBody('passenger', id, password) });
    const flat = { ...(data || {}), ...((data && data.user) || {}) };
    const token = flat.token || flat.accessToken || flat.access_token || flat.jwt;
    if (!token) throw new Error('Login succeeded but no token was found in the response. Check AUTH in src/api.js.');
    setToken(token);
    const u = buildUser(token, flat);
    localStorage.setItem(USER_KEY, JSON.stringify({ name: u.name, role: u.role }));
    setUser(u);
  }, []);

  const register = useCallback(
    (fields) => api(AUTH.registerUrl('passenger'), { method: 'POST', body: AUTH.registerBody('passenger', fields) }),
    []
  );

  return (
    <AuthCtx.Provider value={{ user, login, register, logout }}>
      {children}
    </AuthCtx.Provider>
  );
}

export function useAuth() {
  return useContext(AuthCtx);
}