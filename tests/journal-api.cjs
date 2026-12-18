// The app's data layer (services/journalApi.ts + services/apiClient.ts) talking to a fake TradeTrack server.
const test = require('node:test');
const assert = require('node:assert/strict');
const load = require('./helpers/load-service.cjs');
const shared = new Map();
const api = load('services/apiClient.ts', shared);
const journal = load('services/journalApi.ts', shared);
const { localDateKey } = load('utils/trades.ts', shared);

function server(handler) {
  const calls = [];
  api.configureApi({ baseUrl: 'http://api.test', fetcher: async (url, options) => {
    const call = { url, method: options.method, headers: options.headers, body: options.body ? JSON.parse(options.body) : undefined };
    calls.push(call);
    const [status, payload] = handler(call) ?? [200, {}];
    return new Response(payload === undefined ? null : JSON.stringify(payload), { status });
  } });
  return calls;
}
const trade = { instrument: 'EUR/USD', direction: 'BUY', entryPrice: 1.08, exitPrice: 1.09, positionSize: 1, pnl: 25, session: '',
  strategy: 'Breakout', emotion: 'Calm', durationMinutes: 0, tradeDate: '2026-01-01', notes: '', isDemo: 0 };

test('every request carries the login token and targets the configured server', async () => {
  api.setAuthToken('jwt-123');
  const calls = server(() => [200, []]);
  assert.deepEqual(await journal.getAllTrades(), []);
  assert.equal(calls[0].url, 'http://api.test/api/trades');
  assert.equal(calls[0].method, 'GET');
  assert.equal(calls[0].headers.Authorization, 'Bearer jwt-123');
});

test('a new trade without a time lets the server use "now" and sends the device local date', async () => {
  api.setAuthToken('jwt-123');
  const calls = server(() => [201, {}]);
  await journal.insertTrade(trade);
  assert.equal(calls[0].method, 'POST');
  assert.equal(calls[0].body.timestamp, null);
  assert.equal(calls[0].body.tradeDate, localDateKey(new Date()));
  const at = new Date(2026, 10, 4, 23, 50).toISOString();
  await journal.insertTrade({ ...trade, timestamp: at });
  assert.equal(calls[1].body.tradeDate, '2026-11-04'); // local calendar day, even near UTC midnight
  assert.equal(calls[1].body.timestamp, at);
});

test('editing a legacy trade without a time keeps its original date', async () => {
  const calls = server(() => [200, {}]);
  await journal.updateTrade(7, { ...trade, tradeDate: '2025-12-24' });
  assert.equal(calls[0].url, 'http://api.test/api/trades/7');
  assert.equal(calls[0].method, 'PUT');
  assert.equal(calls[0].body.tradeDate, '2025-12-24');
  assert.equal(calls[0].body.timestamp, null);
});

test('sessions, check-ins and coach state use the right endpoints and bodies', async () => {
  const calls = server(call => call.method === 'DELETE' ? [204, undefined] : [200, {}]);
  await journal.startSession({ mood: 'Calm', stress: 2, notes: '' });
  await journal.startSession();
  await journal.endSession(3);
  await journal.savePostSessionCheckIn(3, { mood: 'Confident', stress: 1, notes: 'ok' });
  await journal.saveCoachSessionState(3, 'key', null);
  assert.equal(await journal.deleteTradeById(9), undefined);
  assert.deepEqual(calls.map(c => `${c.method} ${c.url.replace('http://api.test', '')}`), [
    'POST /api/sessions', 'POST /api/sessions', 'POST /api/sessions/3/end', 'POST /api/sessions/3/checkins/after',
    'PUT /api/coach/states/3', 'DELETE /api/trades/9',
  ]);
  assert.deepEqual(calls[0].body, { checkIn: { mood: 'Calm', stress: 2, notes: '' } });
  assert.deepEqual(calls[1].body, { checkIn: null });
  assert.deepEqual(calls[4].body, { dismissedKey: 'key', breakUntil: null });
});

test('server error messages reach the screen unchanged', async () => {
  server(() => [409, { error: 'Start a personal session before adding a trade.' }]);
  await assert.rejects(journal.insertTrade(trade), e => e.message === 'Start a personal session before adding a trade.' && e.status === 409);
  server(() => [500, undefined]);
  await assert.rejects(journal.getSessions(), /Server error \(HTTP 500\)/);
});

test('an expired token sends the user back to the login screen; a network failure does not', async () => {
  let loggedOut = 0;
  api.setUnauthorizedHandler(() => { loggedOut++; });
  api.setAuthToken('expired');
  server(() => [401, { error: 'Please log in again.' }]);
  await assert.rejects(journal.getAllTrades(), /log in again/);
  assert.equal(loggedOut, 1);
  api.configureApi({ fetcher: async () => { throw new TypeError('offline'); } });
  await assert.rejects(journal.getAllTrades(), e => e.status === 0 && /Cannot reach/.test(e.message));
  assert.equal(loggedOut, 1);
  api.setUnauthorizedHandler(null);
});

test('the server address must be a plain http(s) origin; a phone in Expo Go uses the laptop that serves the app', () => {
  assert.equal(api.resolveApiOrigin('http://localhost:5080', 'android', '192.168.0.74:8081'), 'http://192.168.0.74:5080');
  assert.equal(api.resolveApiOrigin('http://127.0.0.1:5080', 'ios', '10.0.0.5:8081'), 'http://10.0.0.5:5080');
  assert.equal(api.resolveApiOrigin(undefined, 'android', '192.168.137.1:8081'), 'http://192.168.137.1:5080');
  assert.equal(api.resolveApiOrigin('http://localhost:5080', 'web', '192.168.0.74:8081'), 'http://localhost:5080');
  assert.equal(api.resolveApiOrigin('http://localhost:5080', 'android', undefined), 'http://localhost:5080');
  assert.equal(api.resolveApiOrigin('https://api.example.com', 'android', '192.168.0.74:8081'), 'https://api.example.com');
  assert.equal(api.resolveApiOrigin('http://localhost:5080', 'android', '[fe80::1]:8081'), 'http://localhost:5080');
  api.configureApi({ baseUrl: 'http://192.168.0.74:5080' });
  assert.equal(api.apiBaseUrl(), 'http://192.168.0.74:5080');
  assert.equal(api.apiOrigin('http://192.168.0.74:5080'), 'http://192.168.0.74:5080');
  assert.equal(api.apiOrigin(undefined), 'http://localhost:5080');
  for (const bad of ['ftp://x.test', 'http://user:pw@x.test', 'http://x.test/api', 'http://x.test?key=1', 'not a url']) {
    assert.throws(() => api.apiOrigin(bad));
  }
});
