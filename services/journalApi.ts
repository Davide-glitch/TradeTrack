// The journal data layer. It used to run SQL on a local SQLite file; now every call goes to the
// TradeTrack ASP.NET Core API, which stores the data in SQL Server. Function names and types are unchanged,
// so the screens did not need to be rewritten.
import { apiRequest } from './apiClient';
import { localDateKey } from '../utils/trades';
import type { CoachPreferences, Mood } from '../utils/coach';

export interface Trade {
  id: number;
  instrument: string;
  direction: 'BUY' | 'SELL';
  entryPrice: number;
  exitPrice: number;
  positionSize: number;
  pnl: number;
  /** Legacy market-session label (e.g. "London"); used by demo examples. */
  session: string;
  strategy: string;
  emotion: string;
  durationMinutes: number;
  /** Local calendar date on the device, YYYY-MM-DD. */
  tradeDate: string;
  notes: string;
  /** 1 = read-only demo example, 0 = the user's own trade. */
  isDemo: number;
  session_id: number | null;
  timestamp: string | null;
}

export interface TradingSession {
  id: number;
  start_time: string;
  end_time: string | null;
  /** Elapsed seconds; null until the user ends this session. */
  duration: number | null;
  status: 'active' | 'completed';
}

export type TradeInput = Omit<Trade, 'id' | 'session_id' | 'timestamp'> & { timestamp?: string | null };
export interface CheckInInput { mood: Mood; stress: number; notes: string }
export interface SessionCheckIn extends CheckInInput {
  session_id: number;
  phase: 'before' | 'after';
  recorded_at: string;
}
export interface CoachSessionState {
  session_id: number;
  dismissed_key: string;
  break_until: string | null;
}

export const getAllTrades = () => apiRequest<Trade[]>('GET', '/api/trades');

/** Saves into the active session. A blank time means "now" on the server; the device supplies its local date. */
export async function insertTrade(trade: TradeInput): Promise<void> {
  const when = trade.timestamp ? new Date(trade.timestamp) : new Date();
  await apiRequest('POST', '/api/trades', { ...trade, tradeDate: localDateKey(when), timestamp: trade.timestamp ?? null });
}

export async function updateTrade(id: number, trade: TradeInput): Promise<void> {
  const tradeDate = trade.timestamp ? localDateKey(new Date(trade.timestamp)) : trade.tradeDate;
  await apiRequest('PUT', `/api/trades/${id}`, { ...trade, tradeDate, timestamp: trade.timestamp ?? null });
}

export const deleteTradeById = (id: number) => apiRequest<void>('DELETE', `/api/trades/${id}`);
export const resetToDemoTrades = () => apiRequest<void>('POST', '/api/trades/demo/reset');

export const getSessions = () => apiRequest<TradingSession[]>('GET', '/api/sessions');
/** Starts a session and saves the optional "before" check-in in one server transaction. */
export const startSession = (checkIn?: CheckInInput) => apiRequest<TradingSession>('POST', '/api/sessions', { checkIn: checkIn ?? null });
export const endSession = (id: number) => apiRequest<TradingSession>('POST', `/api/sessions/${id}/end`);

export const getCheckIns = () => apiRequest<SessionCheckIn[]>('GET', '/api/checkins');
export const savePostSessionCheckIn = (sessionId: number, input: CheckInInput) =>
  apiRequest<SessionCheckIn>('POST', `/api/sessions/${sessionId}/checkins/after`, input);

export const getCoachPreferences = () => apiRequest<CoachPreferences>('GET', '/api/coach/preferences');
export const saveCoachPreferences = (preferences: CoachPreferences) => apiRequest<CoachPreferences>('PUT', '/api/coach/preferences', preferences);
export const getCoachSessionStates = () => apiRequest<CoachSessionState[]>('GET', '/api/coach/states');
export const saveCoachSessionState = (sessionId: number, dismissedKey: string, breakUntil: string | null) =>
  apiRequest<CoachSessionState>('PUT', `/api/coach/states/${sessionId}`, { dismissedKey, breakUntil });
