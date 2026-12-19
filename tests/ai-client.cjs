// Mobile side of the AI analysis: the answer contract and the AnalysisFeed state machine.
// The server side (history, indicators, Groq, verification, quota) is tested in server/TradeTrack.Api.Tests.
const test = require('node:test');
const assert = require('node:assert/strict');
const load = require('./helpers/load-service.cjs');
const shared = new Map();
const api = load('services/apiClient.ts', shared);
const client = load('services/analysisClient.ts', shared);
const contract = load('services/analysisContract.ts', shared);
const HOUR = 3600000, DAY = 86400000;
const now = Date.parse('2026-11-05T12:30:00Z');
const market = { source: 'kraken', pair: 'BTC/USD' };
const indicators = { rsi14: 55, sma20: 101, sma50: 100, ema20: 101.5, ema50: 100.5,
  macd: { line: 0.4, signal: 0.3, histogram: 0.4 - 0.3, fast: 12, slow: 26, signalPeriod: 9 } };
const modelText = { action: 'WAIT', explanation: 'Server-verified indicator facts for the selected market.',
  conflictingSignals: ['Momentum and trend can disagree.'], uncertainty: 'high', uncertaintyExplanation: 'No news or order book information was supplied.', risks: ['Historical behavior may not persist.'] };
const response = (payload, status = 200, headers) => new Response(payload === undefined ? null : JSON.stringify(payload), { status, headers });
function proposal(clock = Date.now(), selection = market) {
  const daily = selection.source === 'frankfurter';
  return { ...modelText, version: 1, market: selection, provider: 'Groq', model: 'openai/gpt-oss-20b', providerRequestId: 'provider-id-123',
    generatedAt: clock, expiresAt: clock + 60000, dataAsOf: clock - (daily ? DAY : HOUR), fetchedAt: clock - 1000,
    interval: daily ? '1d' : '1h', observationKind: daily ? 'daily-reference' : 'closed-candle',
    ...(selection.pair === 'USD/EUR' ? { derivedFrom: 'EUR/USD' } : {}), observations: 200, lastValue: 300, indicators };
}

test('Proposal contract enforces selected pair, dates, expiry, source kind and valid calculated indicators', () => {
  assert.equal(contract.parseAnalysisProposal(proposal(now), market, now).action, 'WAIT');
  for (const patch of [{ market: { source: 'binance', pair: 'BTC/USDT' } }, { expiresAt: now - 1 }, { dataAsOf: now - DAY }, { interval: '1d' },
    { observations: 24 }, { derivedFrom: 'EUR/USD' }, { lastValue: NaN }, { provider: '' }, { model: 42 }, { generatedAt: now + DAY }]) {
    assert.throws(() => contract.parseAnalysisProposal({ ...proposal(now), ...patch }, market, now));
  }
  assert.throws(() => contract.parseAnalysisProposal({ ...proposal(now), indicators: { ...indicators, rsi14: 101 } }, market, now));
  // A local model can answer instead of Groq; the card shows its name.
  assert.equal(contract.parseAnalysisProposal({ ...proposal(now), provider: 'Local', model: 'qwen3:8b' }, market, now).provider, 'Local');
});

test('Analysis request goes to the TradeTrack API with the login token and only the market selection', async () => {
  api.configureApi({ baseUrl: 'http://api.test', fetcher: async (url, options) => {
    assert.equal(url, 'http://api.test/api/analysis');
    assert.equal(options.method, 'POST');
    assert.equal(options.credentials, 'omit');
    assert.equal(options.headers.Authorization, 'Bearer user-jwt');
    assert.deepEqual(JSON.parse(options.body), market);
    return response({ proposal: proposal(), cached: true });
  } });
  api.setAuthToken('user-jwt');
  const result = await client.requestAnalysis(market, new AbortController().signal);
  assert.equal(result.proposal.action, 'WAIT');
  assert.equal(result.cached, true);
  // Choosing the local model sends its name with the market.
  let body;
  api.configureApi({ fetcher: async (url, options) => {
    body = JSON.parse(options.body);
    return response({ proposal: { ...proposal(), provider: 'Local', model: 'qwen3:8b' }, cached: false });
  } });
  const local = await client.requestAnalysis(market, new AbortController().signal, 'Local');
  assert.deepEqual(body, { ...market, provider: 'Local' });
  assert.equal(local.proposal.model, 'qwen3:8b');
});

test('Server errors, daily limits and malformed answers never become a recommendation', async () => {
  const signal = new AbortController().signal;
  api.setAuthToken('user-jwt');
  api.configureApi({ fetcher: async () => response({ error: "Analysis Unavailable: You have used today's 5 AI analyses." }, 429, { 'Retry-After': '60' }) });
  await assert.rejects(client.requestAnalysis(market, signal), e => /AI analyses/.test(e.message) && e.retryAt > Date.now() + 59000);
  api.configureApi({ fetcher: async () => response({ proposal: proposal() }) });
  await assert.rejects(client.requestAnalysis(market, signal), /invalid/);
  api.configureApi({ fetcher: async () => response({ proposal: { ...proposal(), market: { source: 'binance', pair: 'BTC/USDT' } }, cached: false }) });
  await assert.rejects(client.requestAnalysis(market, signal));
  api.configureApi({ fetcher: async () => { throw new TypeError('network down'); } });
  await assert.rejects(client.requestAnalysis(market, signal), /Cannot reach the TradeTrack server/);
});

test('Mobile analysis is manual, deduplicated and discards obsolete responses after leaving or switching markets', async () => {
  let calls = 0, finish, signal;
  const feed = new client.AnalysisFeed(market, () => {}, async (selected, requestSignal) => {
    calls++; signal = requestSignal; return new Promise(resolve => { finish = resolve; });
  });
  feed.setActive(true); assert.equal(calls, 0);
  const pending = feed.analyze(); await feed.analyze();
  assert.equal(calls, 1); feed.setActive(false); assert.equal(signal.aborted, true);
  finish({ proposal: proposal(), cached: false }); await pending;
  assert.equal(feed.state.proposal, undefined); assert.equal(feed.state.loading, false);
});

test('Mobile timeout ends loading even if a transport ignores abort; its late result is discarded', async t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  let finish, signal;
  const feed = new client.AnalysisFeed(market, () => {}, async (selected, requestSignal) => {
    signal = requestSignal; return new Promise(resolve => { finish = resolve; });
  });
  feed.setActive(true); const pending = feed.analyze();
  t.mock.timers.tick(45000);
  assert.equal(signal.aborted, true); assert.equal(feed.state.loading, false); assert.match(feed.state.error, /timed out/);
  finish({ proposal: proposal(), cached: false }); await pending;
  assert.equal(feed.state.proposal, undefined); assert.match(feed.state.error, /timed out/);
});
