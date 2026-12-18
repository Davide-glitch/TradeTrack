// Web: Metro picks this file instead of tokenStorage.ts. The login token is kept in localStorage.
const KEY = 'tradetrack.authToken';

export const loadToken = async () => globalThis.localStorage?.getItem(KEY) ?? null;
export const saveToken = async (token: string) => { globalThis.localStorage?.setItem(KEY, token); };
export const clearToken = async () => { globalThis.localStorage?.removeItem(KEY); };
