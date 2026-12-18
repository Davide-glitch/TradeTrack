import React, { useRef, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, Text, TextInput, View } from 'react-native';
import { useAuth } from '@/hooks/AuthProvider';
import { apiBaseUrl } from '@/services/apiClient';
import { Button, ui } from './TradingUI';

/** Log in or create an account. Shown whenever nobody is signed in. */
export function LoginScreen() {
  const { login, register, notice, retry } = useAuth();
  const [mode, setMode] = useState<'login' | 'register'>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [name, setName] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);

  const submit = async () => {
    if (lock.current) return;
    if (!email.trim() || !password || (mode === 'register' && !name.trim())) return setError('Fill in every field.');
    lock.current = true; setBusy(true); setError('');
    try {
      if (mode === 'login') await login(email, password);
      else await register(email, password, name);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Something went wrong. Try again.');
    } finally { lock.current = false; setBusy(false); }
  };

  const field = (label: string, value: string, onChange: (v: string) => void, secure = false, kind: 'email' | 'text' = 'text') =>
    <View style={{ gap: 6 }}>
      <Text style={ui.muted}>{label}</Text>
      <TextInput accessibilityLabel={label} style={ui.input} value={value} onChangeText={v => { onChange(v); setError(''); }}
        secureTextEntry={secure} autoCapitalize="none" autoCorrect={false} keyboardType={kind === 'email' ? 'email-address' : 'default'}
        editable={!busy} onSubmitEditing={() => void submit()} placeholderTextColor="#8b949e" />
    </View>;

  return <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={ui.page}>
    <ScrollView contentContainerStyle={[ui.content, { flexGrow: 1, justifyContent: 'center', maxWidth: 480, width: '100%', alignSelf: 'center' }]}
      keyboardShouldPersistTaps="handled">
      <View style={[ui.card, { borderLeftWidth: 4, borderLeftColor: '#58a6ff' }]}>
        <Text style={[ui.title, { fontSize: 26 }]}>TradeTrack</Text>
        <Text style={ui.text}>Trading journal with an anti-tilt coach and an AI market agent.</Text>
      </View>
      <View style={ui.card}>
        <View style={ui.actions}>
          {(['login', 'register'] as const).map(value => <Button key={value} title={value === 'login' ? 'Log in' : 'Create account'}
            secondary={mode !== value} disabled={busy} onPress={() => { setMode(value); setError(''); }} />)}
        </View>
        {mode === 'register' && field('Display name', name, setName)}
        {field('Email', email, setEmail, false, 'email')}
        {field(mode === 'register' ? 'Password (at least 8 characters)' : 'Password', password, setPassword, true)}
        {error ? <Text accessibilityRole="alert" style={ui.red}>{error}</Text> : null}
        {notice && !error ? <Text accessibilityRole="alert" style={ui.red}>{notice}</Text> : null}
        <Button title={busy ? 'Please wait…' : mode === 'login' ? 'Log in' : 'Create account'} disabled={busy} onPress={() => void submit()} />
        {notice ? <Button title="Retry connection" secondary disabled={busy} onPress={() => void retry()} /> : null}
        <Text style={ui.muted}>Your journal is stored in the TradeTrack server database (SQL Server) and protected by your login.</Text>
        <Text style={[ui.muted, { fontSize: 11 }]}>Server: {apiBaseUrl()}</Text>
      </View>
    </ScrollView>
  </KeyboardAvoidingView>;
}
