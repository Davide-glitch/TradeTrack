# TradeTrack: Complete Architecture (Text Diagrams)

> Source: https://github.com/alaa2468/TradeTracker (commit `fb2378d`). Both zip files (`TradeTrack.zip`, `TradeTracker-main.zip`) are byte-for-byte the same commit; only line endings differ.

**In one sentence:** TradeTrack is an Expo / React Native trading-journal app (Android, iOS, Web). It stores every trade, session and feeling **locally on the device in SQLite**, reads **public market prices** directly from Binance, Kraken, Frankfurter and Gold-API, and uses a **Cloudflare Worker backend** only for optional AI market analysis (Groq LLM) and Gold history.

---

## 1. The big picture

```
                                  ┌──────────────────────────────────────────────────────────┐
                                  │                 USER'S DEVICE (phone / browser)          │
                                  │                                                          │
   ┌──────────┐   taps / types    │  ┌────────────────────────────────────────────────────┐  │
   │  TRADER  │ ────────────────► │  │           TradeTrack app (React Native / Expo)     │  │
   │ (person) │ ◄──────────────── │  │                                                    │  │
   └──────────┘   screens / UI    │  │  Screens ─► Components ─► Hooks ─► Services/Utils  │  │
                                  │  │                     │                              │  │
                                  │  │                     ▼                              │  │
                                  │  │              db/database.ts  (data-access layer)   │  │
                                  │  └─────────────────────┬──────────────────────────────┘  │
                                  │                        │ expo-sqlite (SQL calls)         │
                                  │                        ▼                                 │
                                  │  ┌────────────────────────────────────────────────────┐  │
                                  │  │  SQLite file "tradetrack.db"  (LOCAL DATABASE)     │  │
                                  │  │  trades · sessions · session_check_ins ·           │  │
                                  │  │  coach_preferences · coach_session_state           │  │
                                  │  └────────────────────────────────────────────────────┘  │
                                  └───────────────┬───────────────────────────┬──────────────┘
                                                  │ HTTPS GET (no keys)       │ HTTPS POST /v1/analysis
                                                  │ public market data        │ HTTPS GET  /v1/gold/history
                                                  ▼                           ▼
   ┌──────────────────────────────────────────────────────┐   ┌─────────────────────────────────────────────┐
   │            PUBLIC MARKET-DATA APIs (internet)        │   │  CLOUDFLARE WORKER  "tradetrack-market-data" │
   │                                                      │   │  https://tradetrack-market-data.             │
   │  • data-api.binance.vision  (BTC/ETH in USDT)        │   │         alaa-tradetrack.workers.dev          │
   │  • api.kraken.com           (BTC/ETH in USD)         │   │                                              │
   │  • api.frankfurter.dev      (EUR/USD, GBP/USD,       │   │  gold-worker.ts  (router)                    │
   │                              USD/JPY daily rates)    │   │   ├─ GET  /health                            │
   │  • api.gold-api.com/price   (XAU/USD spot)           │   │   ├─ POST /v1/analysis ─► MarketAnalysis DO  │
   └──────────────────────────────────────────────────────┘   │   └─ GET  /v1/gold/history ─► GoldHistory DO │
                                                              │                                              │
                                                              │  Durable Objects = SQLite-backed key/value   │
                                                              │  storage on Cloudflare (cache + quotas)      │
                                                              └───────┬───────────────────┬──────────────────┘
                                                                      │ server-side keys  │
                                                                      ▼                   ▼
                                                     ┌────────────────────────┐  ┌───────────────────────────┐
                                                     │ Groq API (LLM)         │  │ api.gold-api.com/history  │
                                                     │ model openai/gpt-oss-  │  │ (needs GOLD_API_KEY,      │
                                                     │ 20b, JSON-schema output│  │  currently not set → 503) │
                                                     └────────────────────────┘  │ + Binance/Kraken/         │
                                                                                 │   Frankfurter history     │
                                                                                 └───────────────────────────┘
```

**Key idea for the presentation:** there are **two different "databases"**:

| | Local database (main) | Server storage (backend) |
|---|---|---|
| Technology | SQLite through `expo-sqlite` | Cloudflare Durable Objects, SQLite-backed key/value storage |
| Where | Inside the phone / browser | Cloudflare's edge servers |
| Holds | Trades, sessions, check-ins, coach settings (**personal data**) | AI-proposal cache, price-history cache, rate-limit counters (**no personal data**) |
| Connection | In-process library call, no network | Worker code calls `state.storage.get/put` |

---

## 2. Layered architecture of the mobile app

```
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ LAYER 0  ENTRY + PLATFORM                                                                     │
│  package.json "main": "expo-router/entry" → Expo runtime → React Native 0.88 / React 19.3      │
│  app.json (name, Android package com.alaa.tradetrack, plugins, web output)                    │
│  metro.config.js (bundler: .wasm assets + COOP/COEP headers for SQLite on web)                │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 1  ROUTING / SCREENS  (Expo Router, file-based: src/app/)                               │
│  _layout.tsx (root Stack, splash, fonts, initDatabase gate, JournalProvider, dark theme)      │
│  (tabs)/_layout.tsx → index (Dashboard) · journal · analytics · sessions · coach              │
│  agent.tsx (AI Trading Agent) · session/[id].tsx (session details) · +not-found · +html (web) │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 2  UI COMPONENTS  (components/)                                                         │
│  TradingUI (styles, Button, DataSourceSwitch, Metrics, SessionCard, TradeSummary, PnlChart)   │
│  TradeEditor (add/edit trade modal) · CoachUI (CheckInForm, ActiveCoachingCard)               │
│  CryptoMarketPanel · DailyMarketPanel · MarketChart · AnalysisPanel                           │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 3  STATE + HOOKS  (hooks/)                                                              │
│  JournalProvider (React Context: trades, sessions, checkIns, coach prefs/state, demo/real)    │
│  useTrades (refresh on screen focus) · useNow (ticking clock) · useMarketData (crypto feed)   │
│  useReferenceMarket (gold/forex feed)                                                         │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 4  BUSINESS LOGIC  (utils/)               │ LAYER 4  NETWORK SERVICES  (services/)      │
│  statistics.ts (P/L, win rate, time, filters)   │  binance.ts · kraken.ts · markets.ts        │
│  coach.ts (rule-based psychology signals)       │  marketFeed.ts (polling, cancel, cooldown)  │
│  trades.ts (date keys, journal insights)        │  referenceMarkets.ts · referenceFeed.ts     │
│  indicators.ts (RSI, SMA, EMA, MACD)            │  analysisClient.ts · analysisContract.ts    │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 5  DATA ACCESS  (db/database.ts)                                                        │
│  one shared connection · operation queue · migrations (PRAGMA user_version 0→3) · validation  │
│  CRUD: getAllTrades, insertTrade, updateTrade, deleteTradeById, startSession, endSession, ... │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ LAYER 6  STORAGE ENGINE                                                                       │
│  Android/iOS: expo-sqlite native module → SQLite C library → file in app's private folder     │
│  Web: expo-sqlite web → Web Worker → wa-sqlite (WebAssembly) → OPFS browser file system       │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

Rule of the layers: each layer only calls the layer **below** it. Screens never write SQL; only `db/database.ts` does.

---

## 3. Every file in the project and what it does

```
TradeTracker/
├── package.json ............ dependencies (Expo SDK 58, RN 0.88.1, React 19.3, expo-sqlite, expo-router)
│                             + scripts: start, android, ios, web, lint, typecheck, test
├── package-lock.json ....... exact versions of all ~800 installed packages
├── app.json ................ Expo config: name TradeTrack v1.0.1, icon, splash, scheme "tradetrack",
│                             Android package com.alaa.tradetrack (versionCode 2), plugins
│                             (expo-router, expo-splash-screen, expo-sqlite, expo-status-bar,
│                             expo-web-browser), typed routes, EAS projectId, owner
├── eas.json ................ EAS Build profile "preview": Android APK + backend URL env var
├── tsconfig.json ........... TypeScript strict mode + "@/..." path alias to project root
├── metro.config.js ......... Metro bundler: .wasm as asset, package exports, COOP/COEP headers
├── eslint.config.js ........ ESLint with eslint-config-expo
├── .env.example ............ template: EXPO_PUBLIC_MARKET_BACKEND_URL=
├── .env .................... (local, git-ignored) backend URL for development
├── .gitignore / .easignore . keep secrets, builds, databases and backend out of git / APK
├── AGENTS.md ............... instructions for AI coding agents working on this repo
│
├── src/app/ ................ ROUTES (Expo Router: every file = a screen/URL)
│   ├── _layout.tsx ......... ROOT: splash screen, loads SpaceMono font, awaits initDatabase(),
│   │                         wraps everything in ThemeProvider(Dark) + JournalProvider + Stack
│   ├── +html.tsx ........... web only: HTML shell (<head>, dark background, scroll reset)
│   ├── +not-found.tsx ...... 404 screen
│   ├── agent.tsx ........... /agent: category switch Crypto | Gold | Forex
│   ├── session/[id].tsx .... /session/:id: one session's details, check-ins, reflection, trades
│   └── (tabs)/ ............. bottom tab navigator (the group name is not in the URL)
│       ├── _layout.tsx ..... Tabs: Dashboard, Journal, Analytics, Sessions, Coach (+ icons)
│       ├── index.tsx ....... / Dashboard: P/L, win rate, timeframe filter, goals, recent trades
│       ├── journal.tsx ..... /journal: list, search, add/edit (TradeEditor), 2-tap delete
│       ├── analytics.tsx ... /analytics: profit factor, avg win/loss, per emotion, per instrument
│       ├── sessions.tsx .... /sessions: start/end session, check-ins, coaching card, history
│       └── coach.tsx ....... /coach: weekly habits, journal observations, coaching thresholds
│
├── components/ ............. REUSABLE UI
│   ├── TradingUI.tsx ....... shared styles (ui), Button, DataSourceSwitch, Metrics,
│   │                         SessionCard, TradeSummary, PnlChart (last 10 trades)
│   ├── TradeEditor.tsx ..... modal form → insertTrade() / updateTrade()
│   ├── CoachUI.tsx ......... CheckInForm (mood + stress 1-5), ActiveCoachingCard (break timer)
│   ├── CryptoMarketPanel.tsx Binance/Kraken prices + 24h hourly chart (+ AI panel for Kraken)
│   ├── DailyMarketPanel.tsx  Gold spot / Forex daily rates + history chart (+ AI panel for Forex)
│   ├── MarketChart.tsx ..... bar chart of hourly closes, built from plain Views (no chart library)
│   └── AnalysisPanel.tsx ... access code + 18+ checkbox → backend AI analysis → shows proposal
│
├── hooks/ .................. STATE
│   ├── JournalProvider.tsx . React Context; loads 5 queries in parallel; real/demo mode; refresh()
│   ├── useTrades.ts ........ returns journal data and refreshes whenever a screen gains focus
│   ├── useNow.ts ........... clock that ticks only while the screen is focused + app is active
│   ├── useMarketData.ts .... runs MarketFeed every 30 s while focused
│   └── useReferenceMarket.ts runs ReferenceFeed (Gold every 30 s, Forex hourly)
│
├── services/ ............... NETWORK (all public GET, credentials: 'omit', 10 s timeout)
│   ├── binance.ts .......... ticker + 24 hourly klines, strict parsing, Retry-After handling
│   ├── kraken.ts ........... Ticker + OHLC, Kraken pair-key aliases, throttling errors
│   ├── markets.ts .......... common interface over both exchanges (BTC, ETH)
│   ├── marketFeed.ts ....... polling class: cancel on switch, shared cooldowns per exchange
│   ├── referenceMarkets.ts . Frankfurter (forex) + gold-api (spot) + backend gold history
│   ├── referenceFeed.ts .... polling class for gold/forex, in-memory cache per pair
│   ├── analysisContract.ts . shared app+backend types and validators for AI requests/answers
│   └── analysisClient.ts ... POST /v1/analysis with Bearer access code, 45 s timeout
│
├── utils/ .................. PURE LOGIC (no UI, no network, easy to test)
│   ├── statistics.ts ....... summarize, filterTrades, sessionSeconds, tradingSeconds, formats
│   ├── coach.ts ............ MOODS, preferences validation, sessionSignals, weeklyInsights
│   ├── trades.ts ........... localDateKey, coachInsight, parsePnl
│   └── indicators.ts ....... RSI(14) Wilder, SMA(20/50), EMA(20/50), MACD(12,26,9)
│
├── db/
│   └── database.ts ......... THE ONLY FILE THAT TALKS TO THE DATABASE (see section 5)
│
├── backend/ ................ CLOUDFLARE WORKER (separate deployment, never inside the app)
│   ├── wrangler.jsonc ...... worker name, entry file, 2 Durable Object bindings + migrations
│   ├── gold-worker.ts ...... main fetch(): /health, /v1/analysis, /v1/gold/history;
│   │                         class GoldHistory (1 upstream call/hour, 24 h cache)
│   ├── analysis-worker.ts .. handleAnalysis (auth, size limit, CORS) + class MarketAnalysis
│   │                         (one at a time, 20 AI calls/day, 60 s cooldown, proposal cache)
│   ├── analysisData.ts ..... downloads + validates 100-200 candles / daily rates
│   ├── historyCache.ts ..... caches history in DO storage, exponential back-off on failures
│   ├── aiProvider.ts ....... calls Groq chat/completions with strict JSON schema
│   └── explanationValidation.ts replaces AI prose with server-verified factual wording
│
├── tests/ .................. 116 tests, Node's built-in test runner (npm test)
│   ├── helpers/load-service.cjs  transpiles .ts on the fly with TypeScript
│   ├── regressions.cjs ..... database + coach + statistics (real SQL on node:sqlite :memory:)
│   ├── market.cjs / kraken.cjs / reference-markets.cjs  network services with fake fetch
│   ├── ai-analysis.cjs ..... backend analysis flow, quotas, contracts
│   ├── explanation-validation.cjs / history-cache.cjs / gold-backend.cjs
│
├── docs/ ................... original project documentation (implementation, testing, Android)
│   └── presentation/ ....... ◄ these presentation files
│
└── assets/ ................. icon.png, splash-icon.png, favicon.png, Android adaptive icons,
                              fonts/SpaceMono-Regular.ttf
```

---

## 4. Navigation map (what the user can open)

```
Root Stack (src/app/_layout.tsx)
│
├── (tabs)  ── bottom tab bar ──────────────────────────────────────────────┐
│     ├── Dashboard  "/"            ── button ──► /agent                     │
│     │                             ── button ──► /sessions                  │
│     ├── Journal    "/journal"     ── + Log Trade ──► TradeEditor (modal)   │
│     ├── Analytics  "/analytics"   ── SessionCard ──► /session/[id]         │
│     ├── Sessions   "/sessions"    ── SessionCard ──► /session/[id]         │
│     └── Coach      "/coach"       ── button ──► /sessions                  │
│                                                                           │
├── agent          "/agent"         Crypto ─► CryptoMarketPanel             │
│                                    Gold   ─► DailyMarketPanel(Gold)        │
│                                    Forex  ─► DailyMarketPanel(Forex)       │
├── session/[id]   "/session/5"     details + after-session reflection      │
└── +not-found     any other URL                                            │
```

---

## 5. Local database schema (SQLite file `tradetrack.db`, version 3)

```
┌──────────────────────────────────────┐         ┌───────────────────────────────────────────┐
│ sessions                             │         │ trades                                    │
├──────────────────────────────────────┤         ├───────────────────────────────────────────┤
│ PK id          INTEGER AUTOINCREMENT │◄───┐    │ PK id              INTEGER AUTOINCREMENT  │
│    start_time  TEXT NOT NULL (ISO)   │    │    │    instrument      TEXT NOT NULL          │
│    end_time    TEXT  (NULL = active) │    │    │    direction       TEXT 'BUY' | 'SELL'    │
│    duration    REAL  seconds         │    │    │    entryPrice      REAL NOT NULL          │
│    status      'active'|'completed'  │    │    │    exitPrice       REAL NOT NULL          │
│ CHECK active ⇒ end/duration NULL     │    │    │    positionSize    REAL NOT NULL          │
│ CHECK completed ⇒ end set, dur ≥ 0   │    │    │    pnl             REAL NOT NULL          │
│ UNIQUE INDEX one_active_session      │    │    │    session         TEXT (market label)    │
│   ON (status) WHERE status='active'  │    │    │    strategy        TEXT NOT NULL          │
└──────────────────────────────────────┘    │    │    emotion         TEXT NOT NULL          │
        ▲              ▲                    │    │    durationMinutes INTEGER NOT NULL       │
        │ 1            │ 1                  │    │    tradeDate       TEXT 'YYYY-MM-DD'      │
        │              │                    │    │    notes           TEXT                   │
        │ 0..2         │ 0..1               └────┤ FK session_id      INTEGER → sessions.id  │
┌───────┴──────────────────────────┐        1:N  │    timestamp       TEXT ISO date-time     │
│ session_check_ins                │             │    isDemo          INTEGER 0 | 1          │
├──────────────────────────────────┤             │ INDEX trades_session_id ON (session_id)   │
│ PK,FK session_id → sessions.id   │             └───────────────────────────────────────────┘
│ PK    phase  'before' | 'after'  │
│       mood   one of 6 moods      │   ┌──────────────────────────────────────────────────┐
│       stress INTEGER 1..5        │   │ coach_session_state                              │
│       notes  TEXT default ''     │   ├──────────────────────────────────────────────────┤
│       recorded_at TEXT ISO       │   │ PK,FK session_id → sessions.id                   │
└──────────────────────────────────┘   │       dismissed_key TEXT  (which alert was hidden)│
                                       │       break_until   TEXT  (5-minute break end)   │
┌──────────────────────────────────┐   └──────────────────────────────────────────────────┘
│ coach_preferences (single row)   │
├──────────────────────────────────┤   PRAGMA foreign_keys = ON
│ PK id = 1  (CHECK id = 1)        │   PRAGMA user_version = 3   (schema version number)
│    value TEXT  (JSON: frequent-  │
│    Trades, windowMinutes,        │   Demo data: 30 rows in trades with isDemo = 1,
│    consecutiveLosses,            │   inserted once on first launch (version 0, empty table).
│    longSessionMinutes)           │
└──────────────────────────────────┘
```

---

## 6. Data flows

### 6a. App start-up

```
User opens app
   │
   ▼
expo-router/entry ─► src/app/_layout.tsx  (splash screen stays visible)
   │                       │
   │                       ├─► useFonts(SpaceMono)
   │                       └─► initDatabase()
   │                              │  openDatabaseAsync('tradetrack.db')     ← opens/creates the file
   │                              │  PRAGMA foreign_keys = ON
   │                              │  BEGIN TRANSACTION
   │                              │    CREATE TABLE IF NOT EXISTS trades
   │                              │    PRAGMA user_version → 0 ? seed 30 demo trades
   │                              │    CREATE TABLE sessions + unique active index
   │                              │    ALTER TABLE trades ADD session_id / timestamp (if missing)
   │                              │    CREATE check-ins / coach tables, PRAGMA user_version = 3
   │                              │  COMMIT   (any error → ROLLBACK, nothing half-done)
   ▼                              ▼
fonts loaded AND database ready ─► hide splash ─► <JournalProvider> ─► Tabs ─► Dashboard
                                                      │
                                                      └─► Promise.all([getAllTrades, getSessions,
                                                           getCheckIns, getCoachPreferences,
                                                           getCoachSessionStates])  → React state
```

### 6b. Logging a trade (write path)

```
Sessions tab: "Start Session" ─► CheckInForm ─► startSession(checkIn)
      │                                            └─ TRANSACTION: INSERT sessions(active)
      │                                                            INSERT session_check_ins(before)
      ▼
Journal tab: "+ Log Trade" ─► TradeEditor (modal) ─► validate in UI (parsePnl, positive prices, time)
      │
      ▼
insertTrade(input) in db/database.ts
      │  validateTrade()                       (second validation, independent of the UI)
      │  queued(...)                           (waits for any running DB operation)
      │  SELECT * FROM sessions WHERE status='active'   → no session? error
      │  validateTimestamp()                   (not in the future, inside the session)
      │  INSERT INTO trades (...15 columns) VALUES (?, ?, ..., ?)   ← parameterized
      ▼
onSaved() ─► JournalProvider.refresh() ─► re-SELECT everything ─► setState ─► all screens re-render
```

### 6c. Live crypto prices (public internet, no backend)

```
/agent (Crypto) ─► useMarketData ─► MarketFeed.setActive(true)
   every 30 s while the screen is focused and the app is in foreground:
   fetchExchangeData('binance' | 'kraken')
      ├─ GET https://data-api.binance.vision/api/v3/ticker/price?symbol=BTCUSDT
      ├─ GET https://data-api.binance.vision/api/v3/klines?symbol=BTCUSDT&interval=1h&limit=24
      ├─ (same for ETHUSDT)                       or Kraken /0/public/Ticker + /0/public/OHLC
      ▼
   strict parse (positive numbers, exact 1-hour spacing) ─► merge ─► state ─► MarketChart
   HTTP 429/418 → read Retry-After → cooldown; screen loses focus → AbortController cancels
```

### 6d. AI market analysis (app → backend → Groq)

```
AnalysisPanel: access code + "I am 18 or older" + Analyze Market
   │ POST https://tradetrack-market-data.alaa-tradetrack.workers.dev/v1/analysis
   │ Authorization: Bearer <demo access code>     body {"source":"kraken","pair":"BTC/USD"}
   ▼
Worker handleAnalysis(): path check → config check → constant-time code check (SHA-256)
   │                     → body ≤ 1 KB → parseAnalysisMarket (allow-list)
   ▼
Durable Object "MarketAnalysis" (one global instance, one request at a time)
   ├─ cached proposal still valid?  → return {cached:true}
   ├─ quota: 20 calls/day, 60 s between calls (stored in DO storage)
   ├─ cachedAnalysisData(): 100-200 hourly candles / daily rates (cached, back-off on errors)
   ├─ calculateIndicators(): RSI14, SMA20/50, EMA20/50, MACD(12,26,9)
   ├─ analyzeWithModel(): POST api.groq.com ... model openai/gpt-oss-20b, strict JSON schema
   ├─ verifyExplanation(): AI text replaced by server-generated true facts; AI keeps only BUY/SELL/WAIT
   └─ save proposal in DO storage (expires 15 min hourly / 1 h daily) → JSON reply
   ▼
App: parseAnalysisProposal() validates EVERYTHING again → displays action, indicators, risks
```

---

## 7. Backend (Cloudflare Worker) in detail

```
                         Internet request
                               │
                               ▼
               ┌──────────────────────────────────┐
               │ export default { fetch }         │   gold-worker.ts
               │  GET  /health ──────────────────►│── analysisHealth(): configured / issue
               │  *    /v1/analysis ─────────────►│── handleAnalysis()  (analysis-worker.ts)
               │  GET  /v1/gold/history ─────────►│── GoldHistory DO
               │  anything else ─────────────────►│── 404
               └──────────────────────────────────┘
                     │                          │
       idFromName('global-free-analysis-v1')   idFromName('xau-usd-daily-averages')
                     ▼                          ▼
   ┌────────────────────────────────┐   ┌──────────────────────────────────┐
   │ Durable Object MarketAnalysis  │   │ Durable Object GoldHistory       │
   │ storage keys:                  │   │ storage keys:                    │
   │  proposal:<source>:<pair>      │   │  daily       {fetchedAt, rows}   │
   │  quota {date, calls, next}     │   │  nextAttempt (≤ 1 call per hour) │
   │  history:v1:<source>:<pair>    │   └──────────────────────────────────┘
   │  history-provider:v1:<source>  │
   └────────────────────────────────┘
   Secrets (Cloudflare env, never in the app): GROQ_API_KEY, AI_ACCESS_CODE,
   AI_FREE_TIER_CONFIRMED, GOLD_API_KEY (not set → gold history answers 503)
   wrangler.jsonc migrations: v1 new_sqlite_classes [GoldHistory], v2 [MarketAnalysis]
```

---

## 8. Build, run, test and deploy pipeline

```
 Developer PC                                                             Cloud
 ─────────────                                                            ─────
 npm ci / npx expo install   ──► node_modules
 npm test   (node --test)    ──► 116 tests, real SQL on node:sqlite in memory
 npm run typecheck (tsc)     ──► TypeScript strict
 npm run lint (expo lint)    ──► ESLint
 npx expo start --web        ──► Metro bundler :8081 ──► browser (wa-sqlite + OPFS)
 npx expo start              ──► Metro + Expo Go / dev build on phone (QR code)

 eas build -p android --profile preview ───────────────────────► EAS Build servers
        (uploads project minus .easignore: backend/, tests/, docs/)      │
                                                                         ▼
                                                     TradeTrack.apk (installable Android file)

 cd backend && npx wrangler deploy ────────────────────────────► Cloudflare Workers
        npx wrangler secret put GROQ_API_KEY / AI_ACCESS_CODE ...    tradetrack-market-data
```

---

## 9. Technology stack

| Area | Technology | Version | Why it is used |
|---|---|---|---|
| Language | TypeScript (strict) | 6.0 | Type safety for the app and the backend |
| UI framework | React | 19.3 | Components and state |
| Mobile runtime | React Native | 0.88.1 | Native Android/iOS UI from JavaScript |
| Platform / tooling | Expo SDK | 58 | Native modules, builds, dev server |
| Navigation | Expo Router | 58 | File-based routes in `src/app/` |
| Local database | expo-sqlite (SQLite 3) | 58.0.18 | Offline, private, relational storage |
| Web database engine | wa-sqlite (WebAssembly) + OPFS | in expo-sqlite | Same SQL API in the browser |
| Web rendering | react-native-web | 0.21 | Runs the same screens in a browser |
| Animations | react-native-reanimated / worklets | 4.7 / 0.13 | Needed by navigation |
| Icons | @expo/vector-icons (FontAwesome) | 15 | Tab bar icons |
| Backend | Cloudflare Workers + Durable Objects | compat 2026-11-04 | Serverless API, global quota and cache |
| AI | Groq API, model `openai/gpt-oss-20b` | – | Free-tier LLM with JSON-schema output |
| Market data | Binance, Kraken, Frankfurter, Gold-API | public REST | Prices and history |
| Builds | EAS Build | – | Cloud Android APK build |
| Tests | Node test runner + node:sqlite | Node 22+ | Fast tests with real SQL |

---

## 10. Security and privacy decisions (good points for the teacher)

1. **Personal data never leaves the device.** Trades, sessions and feelings stay in local SQLite only.
2. **No secret keys in the app.** The APK contains only a public backend URL (`EXPO_PUBLIC_...`). The Groq and Gold API keys live in Cloudflare secrets.
3. **All SQL uses `?` placeholders.** User text is never glued into SQL, which blocks SQL injection.
4. **Validation happens twice:** in the form (`TradeEditor`) and again in `db/database.ts`. The database also has CHECK constraints, so wrong data is refused at three levels.
5. **Transactions:** a migration or "start session + check-in" either succeeds fully or is rolled back.
6. **Backend hardening:** constant-time access-code comparison, 1 KB request limit, allow-listed markets, CORS headers, `no-store` caching, quotas (20 AI calls/day), Retry-After back-off.
7. **AI output is not trusted:** strict JSON schema, re-validated on the server and again in the app. Free-text explanation is replaced by server-verified facts. No trading is possible from the app.

---

## 11. What was changed during this setup

| Change | Why |
|---|---|
| `npx expo install --fix` (expo 58.0.23→58.0.26, expo-sqlite →58.0.18, router, font, etc.) | `expo-doctor` reported 10 patch-level mismatches; now 20/20 checks pass |
| Removed Expo template leftovers: `(tabs)/two.tsx`, `modal.tsx`, `EditScreenInfo`, `StyledText`, `ExternalLink`, `Themed`, `useColorScheme*`, `useClientOnlyValue*`, `constants/Colors.ts` | Unused starter code (hidden tab, placeholder modal). Removes dead routes and simplifies the architecture |
| `+not-found.tsx` now uses the app's own dark UI styles | It depended on the removed template theme |
| `+html.tsx` page background `#0d1117` | Avoids a white flash on web, because the app always uses a dark theme |
| Dashboard text mentions Crypto, Gold and Forex | The agent supports all three, but the text only mentioned the two crypto exchanges |
| Created `.env` with the deployed backend URL (same value as `eas.json`) | Local runs use the same live backend as the Android build |

Verified after the changes: `npm test` 116/116 passing · `tsc --noEmit` clean · `expo lint` clean · `expo-doctor` 20/20 · web app tested by starting a session, logging a trade, and loading live Binance and Frankfurter data.
