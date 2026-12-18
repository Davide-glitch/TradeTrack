// Pure app logic: P/L input, local dates, statistics and the anti-tilt coach rules (no server, no network).
const assert = require('node:assert/strict');
const { test } = require('node:test');
const load = require('./helpers/load-service.cjs');

const utilities = load('utils/trades.ts');
const statistics = load('utils/statistics.ts');

test('P&L accepts signed decimals and rejects partial, blank and non-finite inputs', () => {
  for (const input of ['', ' ', '125oops', 'Infinity', 'NaN', '1e309', '0x10', '1,500']) {
    assert.equal(utilities.parsePnl(input), undefined, input);
  }
  assert.equal(utilities.parsePnl(' -75.25 '), -75.25);
  assert.equal(utilities.parsePnl('0'), 0);
  assert.equal(utilities.parsePnl('.50'), 0.5);
});

test('local trade dates preserve the device calendar day near UTC midnight', () => {
  assert.equal(utilities.localDateKey(new Date(2026, 9, 21, 0, 30)), '2026-10-21');
});

test('trade date/time input rejects impossible dates and preserves local time', () => {
  for (const input of ['2026-02-31 10:00', '2026-01-01 25:00', '10/22/2026', '2026-13-01 10:00', '']) {
    assert.equal(statistics.parseLocalDateTime(input), undefined);
  }
  const date = new Date(2026, 9, 22, 12, 15, 30);
  assert.equal(statistics.parseLocalDateTime('2026-10-22 12:15:30'), date.toISOString());
  assert.equal(statistics.localDateTime(date), '2026-10-22 12:15:30');
});

test('statistics handle wins, losses, breakeven and an empty journal consistently', () => {
  assert.deepEqual(statistics.summarize([{ pnl: 120 }, { pnl: -30 }, { pnl: 0 }]),
    { pnl: 90, count: 3, wins: 1, losses: 1, breakeven: 1, winRate: 1 / 3 * 100, average: 30 });
  assert.deepEqual(statistics.summarize([]),
    { pnl: 0, count: 0, wins: 0, losses: 0, breakeven: 0, winRate: 0, average: 0 });
});

test('7-day and 30-day filters use inclusive local calendar dates and exclude future days', () => {
  const now = new Date(2026, 9, 22, 12);
  const rows = ['2026-09-22', '2026-09-23', '2026-10-15', '2026-10-16', '2026-10-22', '2026-10-23'].map(tradeDate => ({ tradeDate }));
  assert.deepEqual(statistics.filterTrades(rows, 'WEEK', now).map(t => t.tradeDate), ['2026-10-16', '2026-10-22']);
  assert.equal(statistics.filterTrades(rows, 'MONTH', now).length, 4);
  assert.equal(statistics.filterTrades(rows, 'ALL', now).length, 6);
});

test('trading duration clips sessions at calendar boundaries and includes active elapsed time', () => {
  const now = new Date(2026, 9, 22, 12);
  const ended = { start_time: new Date(2026, 9, 15, 23).toISOString(), end_time: new Date(2026, 9, 16, 1).toISOString(), duration: 7200, status: 'completed' };
  const active = { start_time: new Date(2026, 9, 22, 10).toISOString(), end_time: null, duration: null, status: 'active' };
  const outside = { start_time: new Date(2026, 8, 1).toISOString(), end_time: new Date(2026, 8, 2).toISOString(), duration: 86400, status: 'completed' };
  assert.equal(statistics.tradingSeconds([ended, active, outside], 'WEEK', now), 3 * 3600);
  assert.equal(statistics.tradingSeconds([ended, active], 'ALL', now), 4 * 3600);
  assert.equal(statistics.sessionSeconds(ended, now.getTime()), 7200);
  assert.equal(statistics.sessionSeconds(active, now.getTime()), 7200);
  assert.equal(statistics.sessionSeconds(active, Date.parse(active.start_time) - 1000), 0);
});

test('overlap trades contribute to both constituent session metrics', () => {
  assert.equal(utilities.belongsToSession('London/NY Overlap', 'New York'), true);
  assert.equal(utilities.belongsToSession('London/NY Overlap', 'London'), true);
  assert.equal(utilities.belongsToSession('London/NY Overlap', 'Tokyo'), false);
});

test('coach session ranking follows actual results rather than preferring London', () => {
  const trades = [{ pnl: -50, session: 'London', emotion: 'Calm' }, { pnl: 120, session: 'Tokyo', emotion: 'Calm' }];
  assert.match(utilities.coachInsight(trades, 'SESSION'), /^Tokyo: \$120.00/);
  assert.match(utilities.coachInsight(trades, 'SUMMARY'), /\$70.00/);
  assert.equal(utilities.questionKind('What is my mood performance?'), 'MOOD');
  assert.equal(utilities.questionKind('Who will win tomorrow?'), undefined);
});


const coach = load('utils/coach.ts');
const coachNow = new Date(2026, 10, 4, 14, 0, 0).getTime();
const coachSession = { id: 71, status: 'active', start_time: new Date(coachNow - 120 * 60000).toISOString(), end_time: null, duration: null };
function coachTrade(id, minutesAgo, pnl = -10, extra = {}) {
  const timestamp = new Date(coachNow - minutesAgo * 60000).toISOString();
  return { id, timestamp, session_id: 71, isDemo: 0, pnl, emotion: 'Calm', tradeDate: utilities.localDateKey(new Date(timestamp)), ...extra };
}

test('coaching thresholds include exact boundaries and work with unsorted trades', () => {
  const trades = [30, 20, 10, 5, 0].map((ago, i) => coachTrade(i + 1, ago));
  const signals = coach.sessionSignals([...trades].reverse(), coachSession, [], undefined, coachNow, true);
  assert.deepEqual(signals.map(s => s.kind), ['frequency', 'losses', 'duration']);
  assert.match(signals.find(s => s.kind === 'losses').text, /5 consecutive/);
  const below = coach.sessionSignals(trades.slice(0, 2), { ...coachSession, start_time: new Date(coachNow - 119.99 * 60000).toISOString() }, [], undefined, coachNow, true);
  assert.deepEqual(below, []);
});

test('frequency uses a sliding window rather than a session-wide count', () => {
  const trades = [100, 80, 60, 40, 20].map((ago, i) => coachTrade(i, ago, 1));
  assert.equal(coach.sessionSignals(trades, coachSession, [], undefined, coachNow).some(s => s.kind === 'frequency'), false);
  const burst = [90, 89, 88, 87, 86].map((ago, i) => coachTrade(i, ago, 1));
  assert.equal(coach.sessionSignals(burst, coachSession, [], undefined, coachNow).some(s => s.kind === 'frequency'), true);
  assert.equal(coach.sessionSignals(burst, coachSession, [], undefined, coachNow, true).some(s => s.kind === 'frequency'), false);
});

test('breakeven and wins reset loss streaks; active coaching uses the current streak', () => {
  const rows = [coachTrade(1, 20), coachTrade(2, 15), coachTrade(3, 10), coachTrade(4, 5, 0)];
  assert.equal(coach.sessionSignals(rows, coachSession, [], undefined, coachNow).some(s => s.kind === 'losses'), true);
  assert.equal(coach.sessionSignals(rows, coachSession, [], undefined, coachNow, true).some(s => s.kind === 'losses'), false);
  rows[2].pnl = 1;
  assert.equal(coach.sessionSignals(rows, coachSession, [], undefined, coachNow).some(s => s.kind === 'losses'), false);
});

test('demo, unknown times, unrelated sessions and future trades cannot trigger behavior signals', () => {
  const rows = Array.from({ length: 10 }, (_, i) => coachTrade(i, 0, -1, { isDemo: 1 }));
  rows.push(...Array.from({ length: 10 }, (_, i) => coachTrade(i + 10, 0, -1, { timestamp: null })));
  rows.push(...Array.from({ length: 10 }, (_, i) => coachTrade(i + 20, -10, -1)));
  rows.push(...Array.from({ length: 10 }, (_, i) => coachTrade(i + 30, 0, -1, { session_id: 99 })));
  assert.deepEqual(coach.sessionSignals(rows, { ...coachSession, start_time: new Date(coachNow - 60000).toISOString() }, [], undefined, coachNow), []);
});

test('reported stress and frustration prompt reflection without inferring emotion from losses', () => {
  const checkIn = { session_id: 71, phase: 'before', mood: 'Calm', stress: 4, recorded_at: coachSession.start_time, notes: '' };
  assert.ok(coach.sessionSignals([], coachSession, [checkIn], undefined, coachNow).some(s => s.kind === 'emotion'));
  assert.ok(coach.sessionSignals([coachTrade(1, 0, 1, { emotion: 'Frustrated' })], coachSession, [], undefined, coachNow, true).some(s => s.kind === 'emotion'));
  assert.equal(coach.sessionSignals([coachTrade(1, 60, 1, { emotion: 'Stressed' })], coachSession, [], undefined, coachNow, true).some(s => s.kind === 'emotion'), false);
  assert.equal(coach.sessionSignals([coachTrade(1, 0)], coachSession, [], undefined, coachNow).some(s => s.kind === 'emotion'), false);
});

test('weekly insights use seven local dates, exclude demos/future days, and compare previous dates', () => {
  const date = new Date(coachNow);
  const key = offset => utilities.localDateKey(new Date(date.getFullYear(), date.getMonth(), date.getDate() + offset));
  const rows = [0, -6, -7, -13, -14, 1].map((offset, i) => coachTrade(i, 0, 1, { timestamp: null, session_id: null, tradeDate: key(offset) }));
  rows.push(coachTrade(99, 0, 1, { isDemo: 1 }));
  const result = coach.weeklyInsights(rows, [], [], undefined, date);
  assert.equal(result.startKey, key(-6));
  assert.match(result.lines[0], /2 personal trades/);
  assert.match(result.lines[1], /\+0 trades.*\(2\)/);
  assert.ok(result.lines.some(line => /2 trades lack/.test(line)));
  assert.ok(result.lines.some(line => /Missing feelings are left unknown/.test(line)));
});

test('weekly stress pairs and personalized discipline goals follow the recorded evidence', () => {
  const session = { ...coachSession, status: 'completed', end_time: new Date(coachNow).toISOString(), duration: 7200 };
  const checkIns = [{ session_id: 71, phase: 'before', mood: 'Calm', stress: 1, recorded_at: session.start_time },
    { session_id: 71, phase: 'after', mood: 'Stressed', stress: 4, recorded_at: session.end_time }];
  const rows = [20, 15, 10, 5, 0].map((ago, i) => coachTrade(i, ago));
  const result = coach.weeklyInsights(rows, [session], checkIns, undefined, new Date(coachNow));
  assert.ok(result.lines.some(line => /\+3.0 points/.test(line)));
  assert.ok(result.lines.some(line => /Calm → Stressed/.test(line)));
  assert.match(result.goal, /Before each entry/);
  // Removing the burst and long duration changes the suggested habit.
  const empty = coach.weeklyInsights([], [], [], undefined, new Date(coachNow));
  assert.match(empty.goal, /before and after check-in/);
});

test('weekly session time is clipped at the local week boundary and excludes previous-week loss streaks', () => {
  const now = new Date(2026, 10, 4, 0, 30);
  const boundary = new Date(2026, 9, 29, 0, 0);
  const session = { id: 71, start_time: new Date(boundary.getTime() - 3 * 3600000).toISOString(),
    end_time: new Date(boundary.getTime() + 60 * 60000).toISOString(), status: 'completed', duration: 4 * 3600 };
  const rows = [1, 2, 3].map((id) => coachTrade(id, 0, -1, {
    timestamp: new Date(boundary.getTime() - id * 60000).toISOString(), tradeDate: utilities.localDateKey(new Date(boundary.getTime() - id * 60000)),
  }));
  const result = coach.weeklyInsights(rows, [session], [], undefined, now);
  assert.match(result.lines[2], /0 sessions met.*0 had a loss.*0 reached/);
});
