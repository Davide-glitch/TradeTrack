import { ApiRequestError, apiRequest } from './apiClient';
import { parseAnalysisProposal, record, type AnalysisMarket, type AnalysisProposal } from './analysisContract';

export class AnalysisRequestError extends Error {
  constructor(message: string, readonly retryAt = 0) { super(message); }
}
export interface AnalysisState { loading: boolean; proposal?: AnalysisProposal; error?: string; retryAt: number; cached?: boolean }

/** Asks the TradeTrack server (POST /api/analysis, authenticated with the user's JWT) and re-validates the answer. */
/** `provider` picks the AI model ("Groq" or "Local"); without it the server uses its default. */
export async function requestAnalysis(market: AnalysisMarket, signal: AbortSignal, provider?: string): Promise<{ proposal: AnalysisProposal; cached: boolean }> {
  let raw: unknown;
  try {
    raw = await apiRequest<unknown>('POST', '/api/analysis', provider ? { ...market, provider } : market, { signal });
  } catch (error) {
    if (error instanceof ApiRequestError) {
      throw new AnalysisRequestError(error.message.length <= 600 ? error.message : 'Analysis Unavailable: the server could not complete the request.', error.retryAt);
    }
    throw error;
  }
  const payload = record(raw);
  if (typeof payload.cached !== 'boolean') throw new AnalysisRequestError('Analysis response is invalid.');
  return { proposal: parseAnalysisProposal(payload.proposal, market), cached: payload.cached };
}

/** Manual, de-duplicated analysis for one market; late answers after leaving the screen are discarded. */
export class AnalysisFeed {
  state: AnalysisState = { loading: false, retryAt: 0 };
  private active = false;
  private epoch = 0;
  private controller?: AbortController;
  constructor(private market: AnalysisMarket, private publish: (state: AnalysisState) => void, private load = requestAnalysis) {}
  private emit(state: AnalysisState) { this.state = state; this.publish(state); }
  /** Switching model clears a wait or error that came from the other model. */
  clearRetry() { if (this.state.retryAt || this.state.error) this.emit({ ...this.state, retryAt: 0, error: undefined }); }
  setActive(active: boolean) {
    this.active = active;
    if (!active) { this.epoch++; this.controller?.abort(); this.controller = undefined; this.emit({ ...this.state, loading: false }); }
  }
  async analyze(provider?: string) {
    if (!this.active || this.state.loading || (provider !== 'Local' && this.state.retryAt > Date.now())) return;
    const epoch = ++this.epoch, controller = new AbortController(); this.controller = controller;
    this.emit({ loading: true, retryAt: 0 });
    const timer = setTimeout(() => {
      if (this.epoch !== epoch) return;
      this.epoch++; controller.abort(); this.controller = undefined;
      this.emit({ loading: false, retryAt: 0, error: 'Analysis Unavailable: request timed out. Try again later.' });
    }, provider === 'Local' ? 200000 : 45000); // a local model on a laptop is much slower
    try {
      const result = await this.load(this.market, controller.signal, provider);
      if (this.epoch !== epoch || controller.signal.aborted) return;
      this.emit({ loading: false, retryAt: 0, ...result });
    } catch (error) {
      if (this.epoch !== epoch || controller.signal.aborted) return;
      this.emit({ loading: false, retryAt: error instanceof AnalysisRequestError ? error.retryAt : 0,
        error: error instanceof AnalysisRequestError ? error.message : 'Analysis Unavailable: connection failed or the response was invalid. No fallback recommendation was generated.' });
    } finally { clearTimeout(timer); if (this.epoch === epoch) this.controller = undefined; }
  }
}
