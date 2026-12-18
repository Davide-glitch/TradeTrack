// Picks the TradeTrack server address for this device once, at startup (imported first by src/app/_layout.tsx).
// On a phone running the app through Expo Go, the API is on the laptop that served the app, not on "localhost".
// Kept apart from apiClient.ts so the Node tests can load apiClient without React Native.
import Constants from 'expo-constants';
import { Platform } from 'react-native';
import { configureApi, resolveApiOrigin } from './apiClient';

configureApi({ baseUrl: resolveApiOrigin(process.env.EXPO_PUBLIC_API_URL, Platform.OS, Constants.expoConfig?.hostUri) });
