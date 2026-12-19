// AI coach: asks the TradeTrack server (POST /api/coach/ai-advice) for friendly advice based on the user's own journal.
import { ApiRequestError, apiRequest } from './apiClient';

export type CoachFocus = 'overall' | 'performance' | 'sessions';
export interface CoachAdvice {
  provider: string; model: string; generatedAt: number;
  stats: { trades: number; wins: number; losses: number; netProfit: number; winRate: number; longestLossStreak: number; sessions: number };
  summary: string; strengths: string[]; watchOut: string[]; advice: string[]; encouragement: string;
}

const text = (value: unknown, max = 600) => typeof value === 'string' && value.trim().length >= 2 && value.length <= max;
const texts = (value: unknown) => Array.isArray(value) && value.length >= 1 && value.length <= 3 && value.every(item => text(item, 400));
const STAT_KEYS = ['trades', 'wins', 'losses', 'netProfit', 'winRate', 'longestLossStreak', 'sessions'] as const;

export function parseCoachAdvice(value: unknown): CoachAdvice {
  const row = (value && typeof value === 'object' ? value : {}) as Record<string, unknown>;
  const stats = (row.stats && typeof row.stats === 'object' ? row.stats : {}) as Record<string, unknown>;
  if (!text(row.provider, 60) || !text(row.model, 100) || typeof row.generatedAt !== 'number' || !text(row.summary) || !texts(row.strengths)
    || !texts(row.watchOut) || !texts(row.advice) || !text(row.encouragement)
    || !STAT_KEYS.every(key => typeof stats[key] === 'number' && Number.isFinite(stats[key]))) throw new Error('The AI coach returned an invalid answer.');
  return row as unknown as CoachAdvice;
}

/** `provider` picks the model ("Groq" or "Local"); a local model on a laptop needs much longer. */
export async function requestCoachAdvice(provider: string, focus: CoachFocus): Promise<CoachAdvice> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), provider === 'Local' ? 200000 : 45000);
  try {
    return parseCoachAdvice(await apiRequest<unknown>('POST', '/api/coach/ai-advice', { provider, focus }, { signal: controller.signal }));
  } catch (error) {
    if (controller.signal.aborted) throw new Error('The AI coach took too long. Try again.');
    if (error instanceof ApiRequestError) throw new Error(error.message);
    throw error;
  } finally { clearTimeout(timer); }
}
