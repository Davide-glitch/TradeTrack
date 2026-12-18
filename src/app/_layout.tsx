import '@/services/serverAddress'; // picks the server address for this device before any API call
import { useFonts } from 'expo-font';
import { DarkTheme, Stack, ThemeProvider } from 'expo-router';
import * as SplashScreen from 'expo-splash-screen';
import { StatusBar } from 'expo-status-bar';
import { useEffect } from 'react';
import { ActivityIndicator, Text, View } from 'react-native';
import 'react-native-reanimated';

import { LoginScreen } from '@/components/LoginScreen';
import { AuthProvider, useAuth } from '@/hooks/AuthProvider';
import { JournalProvider } from '@/hooks/JournalProvider';

export {
  // Catch any errors thrown by the Layout component.
  ErrorBoundary,
} from 'expo-router';

export const unstable_settings = {
  // Ensure that reloading a stacked screen (e.g. `/agent`) keeps a back button present.
  anchor: '(tabs)',
};

// Prevent the splash screen from auto-hiding before asset loading is complete.
SplashScreen.preventAutoHideAsync();

export default function RootLayout() {
  const [loaded, error] = useFonts({
    SpaceMono: require('../../assets/fonts/SpaceMono-Regular.ttf'),
  });

  // Expo Router uses Error Boundaries to catch errors in the navigation tree.
  useEffect(() => {
    if (error) {
      void SplashScreen.hideAsync();
      throw error;
    }
  }, [error]);

  return (
    <ThemeProvider value={DarkTheme}>
      <StatusBar style="light" />
      <AuthProvider>
        {loaded ? <AuthGate /> : <Loading />}
      </AuthProvider>
    </ThemeProvider>
  );
}

function Loading() {
  return (
    <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', backgroundColor: '#0d1117', gap: 12 }}>
      <ActivityIndicator color="#58a6ff" size="large" />
      <Text accessibilityLiveRegion="polite" style={{ color: '#f0f6fc' }}>Loading TradeTrack…</Text>
    </View>
  );
}

/** Nobody signed in → login screen. Signed in → the app, with that user's journal loaded from the server. */
function AuthGate() {
  const { status, user } = useAuth();
  useEffect(() => {
    if (status !== 'loading') void SplashScreen.hideAsync();
  }, [status]);
  if (status === 'loading') return <Loading />;
  if (status === 'signedOut' || !user) return <LoginScreen />;
  return (
    // key: switching accounts starts from a fresh, empty journal state.
    <JournalProvider key={user.id}>
      <Stack screenOptions={{ headerStyle: { backgroundColor: '#161b22' }, headerTintColor: '#f0f6fc', contentStyle: { backgroundColor: '#0d1117' } }}>
        <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
        <Stack.Screen name="agent" options={{ title: 'AI Trading Agent' }} />
        <Stack.Screen name="session/[id]" options={{ title: 'Personal session' }} />
      </Stack>
    </JournalProvider>
  );
}
