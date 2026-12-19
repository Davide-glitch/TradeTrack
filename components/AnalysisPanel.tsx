import React, { useCallback, useState } from 'react';
import { ActivityIndicator, AppState, Text, TouchableOpacity, View } from 'react-native';
import { useFocusEffect } from 'expo-router';
import { AnalysisFeed, type AnalysisState } from '@/services/analysisClient';
import type { AnalysisMarket } from '@/services/analysisContract';
import { useNow } from '@/hooks/useNow';
import { Button, ui } from './TradingUI';

/** The AI models the server offers (appsettings.json → Analysis:Providers). */
export const MODELS = [{ id: 'Groq', label: 'Groq · gpt-oss-20b (cloud)' }, { id: 'Local', label: 'Qwen3 8B (local)' }];
const number = (value: number) => value.toLocaleString(undefined, { maximumFractionDigits: 6 });
export function AnalysisPanel({ market }: { market: AnalysisMarket }) {
  const [adult, setAdult] = useState(false);
  const [model, setModel] = useState('Local');
  const [state, setState] = useState<AnalysisState>({ loading: false, retryAt: 0 });
  const [feed] = useState(() => new AnalysisFeed(market, setState));
  const now = useNow();
  useFocusEffect(useCallback(() => {
    const update = (active: boolean) => {
      feed.setActive(active);
      if (!active) setAdult(false);
    };
    update(AppState.currentState === 'active');
    const listener = AppState.addEventListener('change', value => update(value === 'active'));
    return () => { listener.remove(); feed.setActive(false); };
  }, [feed]));
  const seconds = Math.max(0, Math.ceil((state.retryAt - now) / 1000));
  const proposal = state.proposal;
  const expired = proposal && (now >= proposal.expiresAt || now < proposal.generatedAt - 60000
    || now - proposal.dataAsOf > (proposal.interval === '1h' ? 2 * 3600000 : 5 * 86400000));
  return <View style={ui.card}>
    <Text style={ui.title}>Online AI analysis · {market.pair}</Text>
    <Text style={ui.muted}>Experimental educational proposals only. AI can be wrong; this is not personal investment advice. No orders can be placed and no profit is guaranteed.</Text>
    {market.source === 'gold' && <Text style={ui.muted}>Gold is analysed from Kraken’s PAXG/USD hourly prices: a token backed by one troy ounce of gold.</Text>}
    {<>
      <Text style={ui.muted}>Runs on the TradeTrack server with your login. The AI key stays on the server; each account has a small daily AI allowance.</Text>
      <TouchableOpacity accessibilityRole="checkbox" accessibilityState={{ checked: adult }} style={[ui.button, ui.secondary]} onPress={() => setAdult(!adult)}>
        <Text style={ui.buttonText}>{adult ? '✓ ' : ''}I am 18 or older</Text>
      </TouchableOpacity>
      <Text style={ui.muted}>AI model</Text>
      <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 8 }}>
        {MODELS.map(option => <TouchableOpacity key={option.id} accessibilityRole="radio" accessibilityState={{ selected: model === option.id }}
          disabled={state.loading} style={[ui.button, model === option.id ? null : ui.secondary, { flexGrow: 1 }]} onPress={() => { setModel(option.id); feed.clearRetry(); }}>
          <Text style={ui.buttonText}>{model === option.id ? '✓ ' : ''}{option.label}</Text>
        </TouchableOpacity>)}
      </View>
      <Button title={state.loading ? 'Analyzing…' : 'Analyze Market'} disabled={!adult || state.loading || (model !== 'Local' && seconds > 0)}
        onPress={() => void feed.analyze(model)} />
      {state.loading && <><ActivityIndicator accessibilityLabel="Requesting online AI analysis" color="#58a6ff" /><Text style={ui.muted}>Fetching server-verified history, calculating indicators, and contacting the AI model…{model === 'Local' ? ' The local model answers in a few seconds.' : ''}</Text></>}
      {model !== 'Local' && seconds > 0 && <Text style={ui.muted}>Retry available in {seconds} seconds.</Text>}
      {state.error && <Text accessibilityRole="alert" style={ui.red}>{state.error}</Text>}
      {expired && <Text accessibilityRole="alert" style={ui.red}>Analysis Unavailable: this proposal has expired. Analyze again.</Text>}
      {proposal && !expired && <View style={{ gap: 8 }}>
        <Text style={[ui.value, ui.blue]}>{proposal.action}</Text>
        <Text style={ui.text}>{proposal.market.source} · {proposal.market.pair} · {proposal.interval} · {proposal.observationKind}</Text>
        {proposal.derivedFrom === 'EUR/USD' && <Text style={ui.blue}>Inverse-derived from EUR/USD · euros per US dollar.</Text>}
        {proposal.derivedFrom === 'PAXG/USD' && <Text style={ui.blue}>Gold price from Kraken’s PAXG/USD (one token = one troy ounce of gold).</Text>}
        <Text style={ui.muted}>Provider: {proposal.provider} · Model: {proposal.model}</Text>
        <Text style={ui.muted}>{state.cached ? 'Cached genuine model response' : 'New model response'} · Generated: {new Date(proposal.generatedAt).toLocaleString()}</Text>
        <Text style={ui.muted}>Source data through: {new Date(proposal.dataAsOf).toLocaleString()} · {proposal.observations} observations</Text>
        <Text style={ui.muted}>Server fetched: {new Date(proposal.fetchedAt).toLocaleString()} · Expires: {new Date(proposal.expiresAt).toLocaleString()}</Text>
        <Text style={ui.text}>Last analyzed value: {number(proposal.lastValue)} {proposal.market.pair.split('/')[1]}</Text>
        <Text style={ui.title}>Calculated indicators</Text>
        <Text style={ui.text}>RSI(14): {number(proposal.indicators.rsi14)}</Text>
        <Text style={ui.text}>SMA(20 / 50): {number(proposal.indicators.sma20)} / {number(proposal.indicators.sma50)}</Text>
        <Text style={ui.text}>EMA(20 / 50): {number(proposal.indicators.ema20)} / {number(proposal.indicators.ema50)}</Text>
        <Text style={ui.text}>MACD(12,26,9): {number(proposal.indicators.macd.line)} · Signal: {number(proposal.indicators.macd.signal)} · Histogram: {number(proposal.indicators.macd.histogram)}</Text>
        <Text style={ui.muted}>Indicators are server-calculated. The AI narrative may still contain errors. Daily reference-rate indicators are not hourly trading signals.</Text>
        <Text style={ui.title}>AI explanation</Text><Text style={ui.text}>{proposal.explanation}</Text>
        <Text style={ui.title}>Conflicting signals</Text>{proposal.conflictingSignals.map((value, i) => <Text key={i} style={ui.text}>• {value}</Text>)}
        <Text style={ui.title}>Uncertainty: {proposal.uncertainty}</Text><Text style={ui.text}>{proposal.uncertaintyExplanation}</Text>
        <Text style={ui.title}>Risks</Text>{proposal.risks.map((value, i) => <Text key={i} style={ui.text}>• {value}</Text>)}
        <Text style={ui.muted}>Provider response ID: {proposal.providerRequestId}. No approval or trade execution controls exist.</Text>
      </View>}
    </>}
  </View>;
}
