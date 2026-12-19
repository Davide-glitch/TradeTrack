import React, { useRef, useState } from 'react';
import { ActivityIndicator, Text, TouchableOpacity, View } from 'react-native';
import { requestCoachAdvice, type CoachAdvice, type CoachFocus } from '@/services/coachAiClient';
import { MODELS } from './AnalysisPanel';
import { Button, ui } from './TradingUI';

const TITLES: Record<CoachFocus, string> = {
  overall: 'AI coach · friendly advice',
  performance: 'AI coach · your results',
  sessions: 'AI coach · your sessions',
};
const money = (value: number) => `${value < 0 ? '-' : '+'}$${Math.abs(value).toFixed(2)}`;

/** Friendly AI coaching from the user's own journal. The numbers come from the server; the AI only explains them. */
export function AiCoachPanel({ focus }: { focus: CoachFocus }) {
  const [model, setModel] = useState('Local');
  const [state, setState] = useState<{ loading: boolean; advice?: CoachAdvice; error?: string }>({ loading: false });
  const busy = useRef(false);
  const ask = async () => {
    if (busy.current) return;
    busy.current = true;
    setState({ loading: true });
    try { setState({ loading: false, advice: await requestCoachAdvice(model, focus) }); }
    catch (error) { setState({ loading: false, error: error instanceof Error ? error.message : 'The AI coach is unavailable. Try again.' }); }
    finally { busy.current = false; }
  };
  const advice = state.advice;
  const list = (items: string[]) => items.map((item, i) => <Text key={i} style={ui.text}>• {item}</Text>);
  return <View style={ui.card}>
    <Text style={ui.title}>{TITLES[focus]}</Text>
    <Text style={ui.muted}>The AI reads your own journal on the TradeTrack server: results, moods, check-ins and sessions. It gives habit and mindset advice only, never buy or sell advice.</Text>
    <Text style={ui.muted}>AI model</Text>
    <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 8 }}>
      {MODELS.map(option => <TouchableOpacity key={option.id} accessibilityRole="radio" accessibilityState={{ selected: model === option.id }}
        disabled={state.loading} style={[ui.button, model === option.id ? null : ui.secondary, { flexGrow: 1 }]} onPress={() => { setModel(option.id); setState({ loading: false }); }}>
        <Text style={ui.buttonText}>{model === option.id ? '✓ ' : ''}{option.label}</Text>
      </TouchableOpacity>)}
    </View>
    <Button title={state.loading ? 'Thinking…' : 'Ask the AI coach'} disabled={state.loading} onPress={() => void ask()} />
    {state.loading && <><ActivityIndicator accessibilityLabel="Asking the AI coach" color="#58a6ff" />
      <Text style={ui.muted}>Reading your journal and asking the AI…{model === 'Local' ? ' The local model answers in a few seconds.' : ''}</Text></>}
    {state.error && <Text accessibilityRole="alert" style={ui.red}>{state.error}</Text>}
    {advice && <View style={{ gap: 6 }}>
      <Text style={ui.muted}>Provider: {advice.provider} · Model: {advice.model}</Text>
      <Text style={ui.muted}>Based on {advice.stats.trades} trades ({advice.stats.wins} wins, {advice.stats.losses} losses, {money(advice.stats.netProfit)}, {advice.stats.winRate}% win rate) and {advice.stats.sessions} sessions</Text>
      <Text style={ui.text}>{advice.summary}</Text>
      <Text style={ui.title}>What you do well</Text>{list(advice.strengths)}
      <Text style={ui.title}>Watch out for</Text>{list(advice.watchOut)}
      <Text style={ui.title}>Try this next time</Text>{list(advice.advice)}
      <Text style={[ui.text, ui.blue]}>{advice.encouragement}</Text>
      <Text style={ui.muted}>AI-written coaching, not financial advice. It can be wrong; the numbers above are calculated by the server.</Text>
    </View>}
  </View>;
}
