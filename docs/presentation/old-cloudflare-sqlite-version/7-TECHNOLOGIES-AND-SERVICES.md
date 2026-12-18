# TradeTrack: Every Technology and Service, Explained

For each item: **What it is** (the category), **What it does in TradeTrack**, and **Why we chose it**. Learn the bold first sentence of each; the rest is for follow-up questions.

---

## 1. The services (things that run somewhere)

There are **3 places code runs**: the **phone** (the app), **Cloudflare** (our backend), and **other companies' public APIs**.

| # | Service | Where it runs | Who owns it | Needs a key? |
|---|---|---|---|---|
| 1 | TradeTrack mobile app | User's phone / browser | Us | No |
| 2 | SQLite database (`tradetrack.db`) | Inside the phone | Us | No |
| 3 | Cloudflare Worker `tradetrack-market-data` | Cloudflare's servers worldwide | Us (deployed to the team's Cloudflare account) | Our own demo access code |
| 4 | Durable Object **MarketAnalysis** | Cloudflare | Us | n/a (internal) |
| 5 | Durable Object **GoldHistory** | Cloudflare | Us | n/a (internal) |
| 6 | **Groq** AI API | Groq's servers | Groq | **Yes**, `GROQ_API_KEY`, stored only on Cloudflare |
| 7 | **Binance** public market data | Binance | Binance | No |
| 8 | **Kraken** public API | Kraken | Kraken | No |
| 9 | **Frankfurter** exchange rates | Frankfurter | Open-source project | No |
| 10 | **Gold-API** | Gold-API | Gold-API | Spot price: no. History: **yes** (`GOLD_API_KEY`, not configured, so Gold history shows an error) |
| 11 | **EAS Build** | Expo's cloud | Expo | Expo account login |
| 12 | **GitHub** | GitHub | Microsoft | Account login |

### 1.1 TradeTrack mobile app
**A cross-platform mobile app written in TypeScript with React Native and Expo; one code base runs on Android, iPhone and web.** It holds 5 tabs (Dashboard, Journal, Analytics, Sessions, Coach), plus the AI Trading Agent screen and session details. It stores the user's trades, sessions and feelings locally, shows live prices, and asks the backend for AI analysis.

### 1.2 SQLite
**SQLite is a small, serverless SQL database engine that stores a whole database in one file; it is built into every Android and iOS phone.** Here it stores 5 tables: `trades`, `sessions`, `session_check_ins`, `coach_preferences`, `coach_session_state`. *Why:* works offline, instant, private (data never leaves the phone), full SQL with transactions and constraints, no server cost. *Weakness:* no backup or sync between devices; uninstalling deletes the data.

### 1.3 Cloudflare (what the teacher asked the other group)
**Cloudflare is a company that runs one of the world's largest server networks (data centers in 300+ cities). Developers use it for security, CDN and serverless computing.**

- **Cloudflare Workers** = **serverless functions**. You upload code and Cloudflare runs it on its servers nearest to each user. There is **no server to rent, install, patch or scale**: each request starts the code in milliseconds, and you pay per request (the free plan includes a daily request allowance).
  *In TradeTrack:* our backend, file `backend/gold-worker.ts`, at `https://tradetrack-market-data.alaa-tradetrack.workers.dev`. It answers 3 routes:
  - `GET /health`: is the backend configured?
  - `POST /v1/analysis`: run an AI market analysis (requires the demo access code).
  - `GET /v1/gold/history`: gold daily averages (needs `GOLD_API_KEY`, currently not set).
- **Durable Objects** = **a single, globally unique "mini-server" with its own private storage** (SQLite-backed key/value). Every request for the same name goes to the **same instance**, so it can hold a counter or cache that is correct for the whole world.
  *In TradeTrack:* **MarketAnalysis** holds the AI quota (20 calls/day, 60 s between calls), the AI answer cache and the price-history cache. **GoldHistory** caches gold data and allows max 1 upstream call per hour.
- **Secrets** = encrypted environment variables only the Worker can read: `GROQ_API_KEY`, `AI_ACCESS_CODE`, `AI_FREE_TIER_CONFIRMED`, `GOLD_API_KEY`.
- **Wrangler** = Cloudflare's command-line tool to deploy (`npx wrangler deploy`) and set secrets (`npx wrangler secret put …`). Config file: `backend/wrangler.jsonc`.

*Why Cloudflare:* free tier, no server management, global and fast, and Durable Objects solve the "one shared quota and cache" problem without running a separate database server. *Alternatives:* AWS Lambda + DynamoDB, Google Cloud Functions + Firestore, a Node.js server on a VPS.

### 1.4 Groq (the AI)
**Groq is a company that runs AI language models on its own very fast chips (LPUs) and sells access through an API compatible with OpenAI's.** We use the open-weight model **`openai/gpt-oss-20b`** through Groq's **free tier**.
*In TradeTrack:* the Worker sends the model the last prices + calculated indicators (RSI, SMA, EMA, MACD) and forces a **strict JSON answer**: `BUY | SELL | WAIT`, explanation, conflicting signals, uncertainty and risks. The server then **replaces the explanation with server-verified facts**, so the user never sees invented ("hallucinated") claims. The AI's real contribution is the **action**. *Why Groq:* free, fast, supports strict JSON-schema output. Gemini was rejected by the team because its terms restrict the free tier for apps distributed to EU users (see `docs/ai-testing.md`).
*Needs a key?* Yes, but it lives **only on Cloudflare**, never in the app. The app user enters a separate **demo access code**.
*Fallback option:* **Cloudflare Workers AI** runs models on Cloudflare itself, so no external key is needed.

### 1.5 Binance, Kraken (crypto prices)
**Two of the largest cryptocurrency exchanges; both offer free public market-data APIs (no account needed).** The app shows BTC and ETH prices (Binance in USDT, Kraken in USD) and a 24-hour hourly chart, refreshing every 30 s while the screen is open. The backend also downloads 100–200 hourly candles from them to calculate indicators for the AI.

### 1.6 Frankfurter (forex)
**A free, open-source API for official daily currency reference rates (based on central bank data such as the European Central Bank).** It supplies EUR/USD, GBP/USD, USD/JPY (and USD/EUR, calculated as 1 ÷ EUR/USD). These are **daily reference rates, not live trading prices**, and the app says so.

### 1.7 Gold-API
**A public API for precious-metal prices.** The spot price (XAU/USD) is free and needs no key. Daily history needs a key on our backend, which is **not configured**, so the Gold history card shows an error. Gold AI analysis is **disabled on purpose** (not enough data points).

### 1.8 EAS Build
**Expo Application Services: Expo's cloud service that compiles the app into an installable Android APK (or iOS build) without Android Studio.** Profile `preview` in `eas.json` → `TradeTrack.apk`.

### 1.9 GitHub
**Git hosting:** the source code lives at `github.com/alaa2468/TradeTracker`.

---

## 2. The libraries and frameworks (code inside the app)

### Core

| Library | Version | What it is | What it does here |
|---|---|---|---|
| **TypeScript** | 6.0 | JavaScript with types | Every file in the app and backend; strict mode catches errors before running |
| **React** | 19.3 | UI library: the screen is built from components that re-draw when their data (state) changes | All screens and components |
| **React Native** | 0.88.1 | Runs React on phones and draws **real native** Android/iOS UI elements (not a web page) | `View`, `Text`, `FlatList`, `TextInput`, `Modal`, `AppState`… |
| **Expo** (SDK 58) | 58.0.26 | A platform and toolkit around React Native: ready native modules, dev server, cloud builds | Runs and builds the whole app |
| **Expo Router** | 58 | **File-based navigation**: every file in `src/app/` is a screen/URL | Tabs, the Agent screen, `/session/[id]` |
| **expo-sqlite** | 58.0.18 | Expo's library connecting JavaScript to SQLite (native on phones, WebAssembly on web) | The only way the app talks to its database (`db/database.ts`) |

### Supporting Expo / React Native libraries

| Library | Used directly? | What it does |
|---|---|---|
| expo-splash-screen | Yes (`_layout.tsx`) | Keeps the launch screen visible until fonts and database are ready |
| expo-font | Yes (`_layout.tsx`) | Loads the SpaceMono font |
| expo-status-bar | Yes | Light status bar on the dark theme |
| @expo/vector-icons | Yes (tab bar) | FontAwesome icons |
| react-native-safe-area-context | Yes (TradeEditor) | Keeps the form away from the notch and home bar |
| react-native-reanimated (+ react-native-worklets) | Imported in `_layout.tsx` | Smooth animations used by navigation |
| react-native-screens | Indirectly (by Expo Router) | Uses native screen containers for performance |
| react-native-web + react-dom | Indirectly (web build) | Lets the same React Native screens run in a browser |
| expo-constants, expo-linking | Indirectly (by Expo Router) | App config at runtime; deep links (`tradetrack://`) |
| expo-symbols, expo-web-browser | **No: leftovers from the Expo starter template** | Not imported by our code (iOS SF Symbols / in-app browser). Safe to remove later |

### Development tools

| Tool | What it does |
|---|---|
| **Metro** | Expo's bundler: turns all TypeScript files into one JavaScript bundle and serves it to phone/browser (`npx expo start`). Our `metro.config.js` adds `.wasm` support and two security headers needed for SQLite on the web |
| **ESLint** (+ eslint-config-expo) | Checks code style and common bugs (`npm run lint`) |
| **tsc** | TypeScript compiler, used for type checking (`npm run typecheck`) |
| **Node.js test runner** + **node:sqlite** | 116 automated tests (`npm test`); database tests run real SQL on an in-memory SQLite |
| **Expo Go** | Phone app to run the project during development by scanning the QR code |

### Inside the backend (Cloudflare Worker)

| Thing | What it is |
|---|---|
| Web standard `fetch`, `Request`, `Response` | The Worker's HTTP API (same as in browsers) |
| `crypto.subtle` (SHA-256) | Compares the access code in constant time, so attackers cannot guess it by timing |
| Durable Object `state.storage.get/put` | Reads and writes the object's persistent storage |
| Shared code from the app: `services/analysisContract.ts`, `utils/indicators.ts`, `services/referenceMarkets.ts` | The **same validation and indicator code** runs in the app and on the server |

---

## 3. Concepts the teacher may name

| Term | One-sentence meaning | Where in TradeTrack |
|---|---|---|
| **Serverless** | You deploy functions, the provider runs and scales them; no server management | Cloudflare Worker |
| **Edge computing** | Code runs in data centers close to the user | Cloudflare network |
| **REST API** | Communication with HTTP verbs (GET, POST) and JSON | Binance, Kraken, Frankfurter, our `/v1/analysis` |
| **CORS** | Browser rule controlling which websites may call an API | Worker sends `Access-Control-Allow-*` headers |
| **Rate limiting / quota** | Limit on how many requests are allowed | 20 AI calls/day, 60 s cooldown, `Retry-After` handling |
| **Caching** | Keeping a result to reuse it instead of recomputing | AI answers per market (15 min / 1 h), price history, gold data |
| **Offline-first** | The app works without internet because data is local | SQLite journal |
| **Migration** | Versioned database structure change that keeps existing data | `PRAGMA user_version` 0 → 3 |
| **ACID transaction** | All-or-nothing database operation | Start session + check-in, migrations |
| **Parameterized query** | SQL with `?` placeholders; prevents SQL injection | Every query in `db/database.ts` |
| **React Context** | Shares data with all screens without passing it manually | `JournalProvider` |
| **LLM** | Large Language Model, an AI trained on text | `gpt-oss-20b` via Groq |
| **Hallucination** | AI stating false facts confidently | Prevented: the server replaces AI prose with verified facts |
| **JSON schema output** | Forcing the AI to answer in an exact structure | `PROPOSAL_SCHEMA` in `backend/aiProvider.ts` |
| **Technical indicators** | Maths on past prices: RSI (momentum 0–100), SMA/EMA (averages), MACD (trend) | `utils/indicators.ts` |
| **OTA / APK** | APK = installable Android file; OTA = updates without reinstalling | EAS Build produces the APK |
