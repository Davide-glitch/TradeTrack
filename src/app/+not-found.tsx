import { Link, Stack } from 'expo-router';
import { Text, View } from 'react-native';
import { ui } from '@/components/TradingUI';

export default function NotFoundScreen() {
  return (
    <>
      <Stack.Screen options={{ title: 'Oops!' }} />
      <View style={[ui.page, { alignItems: 'center', justifyContent: 'center', padding: 20, gap: 15 }]}>
        <Text style={ui.title}>This screen doesn&apos;t exist.</Text>
        <Link href="/" style={{ paddingVertical: 15 }}>
          <Text style={ui.blue}>Go to the Dashboard</Text>
        </Link>
      </View>
    </>
  );
}
