# TradeTrack: Guide for AI agents answering questions about this project

University project (Mobile Systems Applications). A teacher questions an AI agent about the code while the team presents a hand-drawn A3 architecture sheet. **Answers must match the code and the sheet.** Also follow the Expo rules in `AGENTS.md`.

## How to answer
- Answer from the code; name the file and the class/function for every technical claim. Open the file before citing it.
- If something is not implemented, say so plainly. Never present a scalability proposal or a plan as existing code.
- Short answer first, then detail on request. Do not edit files during the presentation unless asked.
- The current architecture is described in `docs/presentation/ARCHITECTURE.md`. Files in `docs/presentation/old-cloudflare-sqlite-version/` describe the PREVIOUS architecture (Cloudflare Worker + on-device SQLite) and are kept only as history.

## What the project is
A trading journal with an anti-tilt psychology coach and an AI market agent. **Three-tier architecture, no BaaS:**
1. **Client:** React Native 0.88 + Expo SDK 58 + TypeScript (Android, iOS, Web), in the repository root (`src/app`, `components`, `hooks`, `services`, `utils`).
2. **Backend:** our own **C# ASP.NET Core 10 Web API** in `server/TradeTrack.Api` (port 5080, Swagger at `/swagger`).
3. **Database:** **Microsoft SQL Server 2022** database `TradeTrackDb`, accessed only by the API through **Entity Framework Core 10** (driver Microsoft.Data.SqlClient). Schema managed by EF Core migrations in `server/TradeTrack.Api/Data/Migrations`.
External: the AI model, called only by the server: Groq `openai/gpt-oss-20b` in the cloud by default, or a local model through Ollama (`qwen3:8b`), chosen by one setting (`Analysis:Provider`); and the public market APIs Binance, Kraken, Frankfurter, Gold-API.

## Mobile app
- `src/app/_layout.tsx`: root. `AuthProvider` wraps the app; `AuthGate` shows `components/LoginScreen.tsx` when signed out, otherwise `JournalProvider` + the navigation stack.
- `hooks/AuthProvider.tsx`: login/register/logout. The JWT is kept in `services/tokenStorage.ts` (expo-secure-store on phones) or `tokenStorage.web.ts` (localStorage on web), and restored at startup via `GET /api/auth/me`.
- `services/apiClient.ts`: the single HTTP client. It adds `Authorization: Bearer <JWT>`, turns `{ "error": ... }` responses into `ApiRequestError`, and sends the user back to the login screen on 401. The server address comes from `EXPO_PUBLIC_API_URL` (`.env`, default `http://localhost:5080`). `services/serverAddress.ts` (imported first by `src/app/_layout.tsx`) calls `resolveApiOrigin` once at startup: on a phone running the app through Expo Go, "localhost" would be the phone itself, so it uses the laptop that served the app (`Constants.expoConfig.hostUri`, e.g. `192.168.0.74:8081` → API `http://192.168.0.74:5080`). Web and installed builds keep the configured address.
- `services/journalApi.ts`: the app's data layer (replaced the old `db/database.ts`). Same function names (`getAllTrades`, `insertTrade`, `startSession`, ...), each now an HTTP call. The device sends its local calendar date (`tradeDate`) because the server cannot know the user's time zone.
- `hooks/JournalProvider.tsx`: React Context that loads trades, sessions, check-ins and coach data in parallel and shows a Retry banner if the server is unreachable.
- Market prices: `services/binance.ts`, `kraken.ts`, `markets.ts`, `marketFeed.ts`, `referenceMarkets.ts`, `referenceFeed.ts`. They poll public APIs directly every 30 s while the screen is open. Gold history comes from the API (`/api/markets/gold/history`).
- AI: `services/analysisClient.ts` (POST `/api/analysis` with the JWT) and `services/analysisContract.ts` (re-validates the answer). `components/AnalysisPanel.tsx` shows it for Kraken and Forex markets; Gold analysis is disabled on purpose.
- App state: market feeds (`hooks/useMarketData.ts`, `hooks/useReferenceMarket.ts`) and the AI panel pause while the app is in the background (React Native `AppState`; on web, when the browser tab or window is hidden), and the AI panel then clears the "I am 18 or older" confirmation. `JournalProvider` reloads the journal when the app becomes active again.
- Web bundling: `app.json` → `extra.router.asyncRoutes.web: false`, so the dev server bundles every screen once at startup and no screen pauses on its first visit during the demo.
- Logic: `utils/statistics.ts`, `utils/coach.ts` (anti-tilt rules: overtrading window, loss streaks, long sessions, reported stress → suggests a 5-minute break), `utils/trades.ts`.

## Backend (`server/TradeTrack.Api`)
- `Program.cs`: DI registration (DbContext with SQL Server, JWT bearer auth, PasswordHasher, CORS, OpenAPI + Swagger UI, AI services); CORS allows any origin (the app sends a Bearer header, no cookies) and lets browsers cache the preflight for 10 minutes (`SetPreflightMaxAge`); applies migrations at startup; `/health` checks the DB and reports the active AI provider (`aiProvider`) and whether the keys are set (`aiKey`: "set", "missing", or "not needed" for a local model; `goldHistoryKey`), never their values.
- Controllers: `AuthController` (register/login/me), `TradesController`, `SessionsController` (sessions + check-ins), `CoachController`, `AnalysisController`. Every query filters by the user id from the JWT `sub` claim (`Auth/JwtTokenService.cs`, `ClaimsPrincipalExtensions.UserId`).
- `Services/JournalRules.cs`: server-side validation (prices > 0, BUY/SELL, trade time inside its session, check-in mood/stress, coach ranges).
- `Contracts/ApiError.cs`: all errors become `{ "error": "message" }` with the right status (400/401/404/409/422/429/503); 429 includes `Retry-After`. Expected errors are logged as one-line warnings; unexpected exceptions become 500 and are logged with a stack trace.
- `Data/TradeTrackDbContext.cs`: tables `Users`, `TradingSessions`, `Trades`, `SessionCheckIns`, `CoachPreferences`, `CoachSessionStates`, `AnalysisCache`, `AiUsage`; CHECK constraints; filtered unique index `UX_TradingSessions_OneActivePerUser` (one active session per user); 7 foreign keys. `Data/DemoTrades.cs` seeds 30 demo trades per new account (in the register transaction).
- Passwords: ASP.NET Core Identity `PasswordHasher` (PBKDF2 + salt). JWT: HMAC-SHA256, 7 days. Secrets (JWT key, `Analysis:GroqApiKey`, `Analysis:GoldApiKey`) live in .NET user-secrets / environment variables, never in git.
- AI pipeline `Analysis/AnalysisService.cs`: allow-list → per-market lock → SQL cache (`AnalysisCache`) → quota from `AiUsage` (per user 5/day, 60 s cooldown, global 20/day; configurable in `appsettings.json` → `Analysis`) → `MarketHistoryService` (download + strict validation of 100–200 prices, memory cache, back-off) → `Indicators` (RSI/SMA/EMA/MACD) → `GroqClient` (OpenAI-compatible chat API with a strict JSON schema, sent to the active provider) → `ExplanationVerifier` (keeps the model's BUY/SELL/WAIT, replaces prose with server-verified facts) → save cache. The AI settings are read through `IOptionsMonitor<AnalysisOptions>`, so a key saved in user-secrets works without restarting the API.
- AI provider switch: `appsettings.json` → `Analysis:Provider` is `Groq` (cloud, needs `Analysis:GroqApiKey`, 25 s limit) or `Local` (Ollama's OpenAI-compatible server at `http://localhost:11434/v1/chat/completions`, model `qwen3:8b`, no key, 180 s limit; the Groq key is never sent to it). Both are defined under `Analysis:Providers` (class `AiProvider` in `Analysis/AnalysisModels.cs`; `AnalysisOptions.Active` picks one). The app also lets the user pick the model per request: `components/AnalysisPanel.tsx` has two buttons ("Groq · gpt-oss-20b (cloud)" and "Qwen3 8B (local)"), and `requestAnalysis` sends `provider` with the market; `AnalysisOptions.Resolve` refuses unknown names. A cached answer is reused only if it came from the chosen provider, and the local model has no daily limit (it costs nothing). The answer card shows the provider and model. Tested on 2026-12-19: with `Local`, a real `qwen3:8b` answer came back in 36 s (Groq takes about 1 s), so Groq stays the default.

## Honest facts
- The AI needs a Groq API key on the server. `SET-GROQ-KEY.cmd` (`scripts/set-groq-key.ps1`) asks for it in a hidden prompt, checks it with Groq, and saves it in .NET user-secrets as `Analysis:GroqApiKey` (outside the repository). The key is never in the code or in git. Without it, `/api/analysis` returns 503 "AI is not configured on the server".
- Gold history needs a free Gold-API key in `Analysis:GoldApiKey` (`SET-GOLD-KEY.cmd`; not configured → 503 and the app says history is unavailable). Gold spot prices work without it.
- The app needs the API running; there is no offline mode now (the journal lives in SQL Server). Phones use **phone mode**: `PHONE-MODE.cmd` (`start-demo.ps1 -Phone`) starts the API with the `lan` launch profile (`http://*:5080`, all network interfaces) and Expo with the laptop's Wi-Fi address in the QR code; the phone runs the app in **Expo Go**. `PHONE-FIREWALL.cmd` (run once, needs administrator approval) adds inbound rules for TCP 5080 and 8081 limited to the local subnet. Verified: the Android and iOS bundles compile and the manifest carries the laptop address; an actual phone has to be tested by the team. The old APK on the phone is the previous architecture; a new installable APK would need an EAS build with the server address and cleartext HTTP (or HTTPS). The main demo uses the web app on the laptop.
- The 5-minute break is a reminder; it does not block logging trades.
- `expo-symbols` and `expo-web-browser` are leftover template packages, not imported by our code.

## Tests
- Backend: `cd server; dotnet test` runs 28 xUnit tests. They cover TypeScript↔C# parity of indicators and explanation text, parsing, and integration tests against a real SQL Server test database `TradeTrackDb_Tests` with fake Groq/exchange responses (auth, user isolation, concurrent session starts, AI cache + quota) and the AI provider switch.
- App: `npm test` runs 70 Node tests (statistics, coach rules, API client, market parsers, AI contract/feed). Also `npm run typecheck` and `npm run lint`.

## Scalability (proposals, not implemented; see ARCHITECTURE.md §8)
- Now: 1 API instance + SQL Server on a laptop; in-memory cache and per-market locks.
- 10,000 users: cloud deployment with several stateless API instances behind a load balancer; Redis for the shared cache and locks; managed SQL; rate limiting; monitoring.
- 1,000,000 users: auto-scaling, read replicas, partitioning `Trades` by `UserId`, background job pre-computing AI per market, SignalR/WebSocket price push, GDPR.
- AI cost is bounded by the number of markets (cache per market), not by users.

## Commands
Everything: `START-DEMO.cmd` (`scripts/start-demo.ps1`: checks SQL Server, starts the API and the web app, prints `/health`) · AI key: `SET-GROQ-KEY.cmd` · optional gold history key: `SET-GOLD-KEY.cmd` · phones: `PHONE-FIREWALL.cmd` once, then `PHONE-MODE.cmd` · API only: `cd server/TradeTrack.Api; dotnet run --launch-profile http` · App: `npm run web` · New migration: `cd server; dotnet ef migrations add <Name> --project TradeTrack.Api --output-dir Data/Migrations`.
