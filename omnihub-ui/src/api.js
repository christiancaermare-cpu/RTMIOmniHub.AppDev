// ─────────────────────────────────────────────────────────────
//  ONE place that talks to your ASP.NET Web API.
//  If a route or body shape differs from your controllers,
//  fix it here (AUTH) or in modules.js (everything else).
// ─────────────────────────────────────────────────────────────
const TOKEN_KEY = 'omnihub_token';
export const getToken = () => localStorage.getItem(TOKEN_KEY);
export const setToken = (t) => (t ? localStorage.setItem(TOKEN_KEY, t) : localStorage.removeItem(TOKEN_KEY));

export class ApiError extends Error {
  constructor(status, message, url, method) {
    super(message);
    this.status = status;
    this.url = url;
    this.method = method;
  }
}

export async function api(path, { method = 'GET', body } = {}) {
  const headers = { Accept: 'application/json' };
  const token = getToken();
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body !== undefined) headers['Content-Type'] = 'application/json';

  let res;
  try {
    res = await fetch(path, { method, headers, body: body !== undefined ? JSON.stringify(body) : undefined });
  } catch {
    throw new ApiError(0, 'Cannot reach the API. Is the Web API running and VITE_API_URL correct?', path, method);
  }

  const text = await res.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }

  if (!res.ok) {
    let msg = data && typeof data === 'object' ? data.message || data.title || data.error : data;
    if (data && data.errors) msg = Object.values(data.errors).flat().join(' ');
    if (res.status === 401 && getToken()) window.dispatchEvent(new Event('omnihub:unauthorized'));
    throw new ApiError(res.status, (typeof msg === 'string' && msg) || res.statusText || `Request failed (${res.status})`, path, method);
  }
  return data;
}

// ---- Auth routes + request bodies (match these to AuthController / SystemFlowDtos.cs) ----
export const AUTH = {
  login: '/api/Auth/login',
  registerUrl: (mode) =>
    mode === 'admin' ? '/api/Auth/register-employee' : '/api/Auth/register-passenger',
  loginBody: (mode, id, password) => ({ username: id, password }),
  registerBody: (mode, f) =>
    mode === 'admin'
      ? { username: f.username, mobileNumber: f.mobileNumber, password: f.password,
          roleId: Number(f.roleId), employeeCode: f.employeeCode, fullName: f.fullName,
          employeeType: f.employeeType, adminLevel: f.adminLevel, assignedTerminal: f.assignedTerminal }
      : { username: f.username, mobileNumber: f.mobileNumber, password: f.password }
};

export function decodeJwt(token) {
  try {
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const json = decodeURIComponent(
      atob(payload).split('').map((c) => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2)).join('')
    );
    return JSON.parse(json);
  } catch {
    return {};
  }
}