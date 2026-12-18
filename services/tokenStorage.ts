// Phones: the login token is kept in the OS secure keystore (Android Keystore / iOS Keychain).
import * as SecureStore from 'expo-secure-store';

const KEY = 'tradetrack.authToken';

export const loadToken = () => SecureStore.getItemAsync(KEY);
export const saveToken = (token: string) => SecureStore.setItemAsync(KEY, token);
export const clearToken = () => SecureStore.deleteItemAsync(KEY);
