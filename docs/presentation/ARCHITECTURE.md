# TradeTrack: Architecture (final version: ASP.NET Core + SQL Server)

> **TradeTrack is a trading journal with an anti-tilt psychology coach and an AI market agent.**
> A **React Native / Expo** app (Android, iOS, Web) talks over HTTP + JSON to our own **C# ASP.NET Core Web API**,
> which stores everything in **Microsoft SQL Server** through **Entity Framework Core**, and calls the **Groq** AI model.
> No BaaS: we own the backend and the database.

---

## 1. The big picture

```
 ┌──────────────────────────────┐      HTTP + JSON        ┌──────────────────────────────────┐   TDS over TCP 1433  ┌─────────────────────┐
 │ MOBILE APP (client)          │  Authorization: Bearer  │ TradeTrack.Api (our backend)     │  Microsoft.Data.     │ SQL SERVER 2022     │
 │ React Native + Expo          │ ──────── JWT ─────────► │ C# · ASP.NET Core 10 · port 5080 │  SqlClient driver    │ database            │
 │ TypeScript                   │ ◄────── JSON ────────── │ Controllers → Services → EF Core │ ───────────────────► │ TradeTrackDb        │
 │ Android · iOS · Web          │                         │ JWT auth · validation · Swagger  │ ◄─────── rows ────── │ 8 tables            │
 └──────────────┬───────────────┘                         └───────────────┬──────────────────┘                      └─────────────────────┘
                │ HTTPS GET (public prices, no keys)                      │ HTTPS (server-only keys)
                ▼                                                         ▼
 ┌──────────────────────────────────────────────┐        ┌──────────────────────────────────────────────────────────┐
 │ Binance · Kraken · Frankfurter · Gold-API    │        │ Groq AI (LLM gpt-oss-20b) · Binance/Kraken/Frankfurter   │
 │ live prices for the charts                   │        │ history for indicators · Gold-API history (optional key) │
 └──────────────────────────────────────────────┘        └──────────────────────────────────────────────────────────┘
```

**Classic three-tier architecture:** presentation (app) → business logic (API) → data (SQL Server).
The phone **never** talks to the database and never holds a database password or an AI key.

---

## 2. Tech stack

| Layer | Technology | Version | Why |
|---|---|---|---|
| Mobile app language | TypeScript (strict) | 6.0 | Type safety |
| Mobile UI | React + React Native | 19.3 / 0.88.1 | Native UI from one code base |
| Mobile platform | Expo SDK + Expo Router | 58 | Native modules, file-based navigation, APK builds (EAS) |
| Token storage | expo-secure-store (phone) / localStorage (web) | 58.0 | Keeps the login token safe |
| **Backend language** | **C#** | 14 (.NET 10) | Strongly typed, fast, made for SQL Server |
| **Backend framework** | **ASP.NET Core Web API** (controllers) | 10.0 | HTTP API, dependency injection, middleware |
| **ORM** | **Entity Framework Core** + SqlServer provider | 10.0.15 | Maps C# classes ↔ tables, LINQ queries, **migrations** |
| **Database driver** | Microsoft.Data.SqlClient (used by EF Core) | — | Speaks SQL Server's TDS protocol, connection pooling |
| **Database** | **Microsoft SQL Server 2022** (Developer Edition) · managed in **SSMS** | 16.0 | Relational DB, constraints, transactions |
| **Authentication** | **JWT** (Microsoft.AspNetCore.Authentication.JwtBearer) | 10.0.15 | Stateless login tokens (HMAC-SHA256) |
| Password hashing | ASP.NET Core Identity `PasswordHasher` | built in | PBKDF2 + salt; passwords never stored |
| API documentation | OpenAPI + Swagger UI (Swashbuckle.AspNetCore.SwaggerUI) | 10.0 / 10.3.1 | Try every endpoint at `/swagger` |
| AI | Groq API, model `openai/gpt-oss-20b` | — | Free-tier LLM with strict JSON output |
| Backend tests | xUnit + Microsoft.AspNetCore.Mvc.Testing | 2.9 / 10.0.15 | 28 tests against a real SQL Server test database |
| App tests | Node.js test runner | Node 22+ | 70 tests (logic, API client, market parsers) |

---

## 3. The backend, layer by layer (`server/TradeTrack.Api`)

```
HTTP request ─► Middleware: exception handler → CORS → JWT authentication → authorization
            ─► Controllers/      (routes, read the user id from the JWT, return DTOs)
            ─► Services/ + Analysis/   (validation rules, AI pipeline, market history)
            ─► Data/TradeTrackDbContext (EF Core: LINQ → SQL, change tracking, transactions)
            ─► Microsoft.Data.SqlClient → SQL Server (TradeTrackDb)
```

| Folder / file | Role |
|---|---|
| `Program.cs` | Startup: registers the database, JWT auth, CORS (any origin, Bearer header, preflight cached 10 min), Swagger, AI services; applies migrations at startup |
| `Controllers/AuthController.cs` | `register`, `login`, `me` |
| `Controllers/TradesController.cs` | Journal CRUD + demo reset |
| `Controllers/SessionsController.cs` | Start/end sessions, before/after check-ins |
| `Controllers/CoachController.cs` | Coach thresholds, break timer / dismissed alert |
| `Controllers/AnalysisController.cs` | AI analysis + gold history |
| `Contracts/Dtos.cs` | JSON shapes sent to/received from the app |
| `Contracts/ApiError.cs` | Every error becomes `{ "error": "message" }` with the right HTTP status |
| `Services/JournalRules.cs` | Server-side validation (never trust the client) |
| `Auth/JwtTokenService.cs` | Creates signed JWTs |
| `Analysis/*` | Indicators (RSI/SMA/EMA/MACD), market history download + validation, Groq client, anti-hallucination verifier, analysis pipeline with quota + cache |
| `Data/Entities.cs`, `Data/TradeTrackDbContext.cs` | The database model + all constraints |
| `Data/DemoTrades.cs` | The 30 demo trades each new account gets |
| `Data/Migrations/` | EF Core migrations (the database's version history) |

### API endpoints

| Method + path | Auth | What it does |
|---|---|---|
| `POST /api/auth/register` | public | Create account (+ 30 demo trades + default coach settings, one transaction), returns JWT |
| `POST /api/auth/login` | public | Check password, returns JWT |
| `GET /api/auth/me` | JWT | Current user |
| `GET /api/trades` | JWT | All my trades |
| `POST /api/trades` | JWT | New trade in my **active** session |
| `PUT /api/trades/{id}` · `DELETE /api/trades/{id}` | JWT | Edit / delete my trade |
| `POST /api/trades/demo/reset` | JWT | Recreate the 30 demo examples |
| `GET /api/sessions` · `POST /api/sessions` | JWT | List / start a session (optional "before" check-in, one transaction) |
| `POST /api/sessions/{id}/end` | JWT | End a session (server records end time + duration) |
| `GET /api/checkins` · `POST /api/sessions/{id}/checkins/after` | JWT | Feelings check-ins |
| `GET/PUT /api/coach/preferences` | JWT | Anti-tilt thresholds |
| `GET /api/coach/states` · `PUT /api/coach/states/{sessionId}` | JWT | Break timer, dismissed alert |
| `POST /api/analysis` | JWT | AI market analysis |
| `GET /api/markets/gold/history` | public | Gold daily averages (needs server key) |
| `GET /health` | public | Is the database reachable? |

---

## 4. The database (SQL Server `TradeTrackDb`)

```mermaid
erDiagram
    Users ||--o{ TradingSessions : has
    Users ||--o{ Trades : owns
    Users ||--o| CoachPreferences : has
    Users ||--o{ AiUsage : "AI calls per day"
    TradingSessions ||--o{ Trades : groups
    TradingSessions ||--o{ SessionCheckIns : "before / after"
    TradingSessions ||--o| CoachSessionStates : "break / alert"
    Users { int Id PK
      nvarchar Email UK
      nvarchar DisplayName
      nvarchar PasswordHash
      datetime2 CreatedAt }
    TradingSessions { int Id PK
      int UserId FK
      datetime2 StartTime
      datetime2 EndTime
      float DurationSeconds
      nvarchar Status }
    Trades { int Id PK
      int UserId FK
      int SessionId FK
      nvarchar Instrument
      nvarchar Direction
      decimal EntryPrice
      decimal ExitPrice
      decimal PositionSize
      decimal Pnl
      nvarchar Strategy
      nvarchar Emotion
      int DurationMinutes
      char TradeDate
      nvarchar Notes
      bit IsDemo
      datetime2 Timestamp }
    SessionCheckIns { int SessionId PK
      nvarchar Phase PK
      nvarchar Mood
      int Stress
      nvarchar Notes
      datetime2 RecordedAt }
    CoachPreferences { int UserId PK
      int FrequentTrades
      int WindowMinutes
      int ConsecutiveLosses
      int LongSessionMinutes }
    CoachSessionStates { int SessionId PK
      nvarchar DismissedKey
      datetime2 BreakUntil }
    AiUsage { int UserId PK
      date Day PK
      int Calls
      datetime2 LastCallAt }
    AnalysisCache { nvarchar Source PK
      nvarchar Pair PK
      nvarchar ProposalJson
      datetime2 GeneratedAt
      datetime2 ExpiresAt }
```

**Rules enforced by SQL Server itself** (so even a buggy client cannot break them):

| Rule | How |
|---|---|
| Only one active session per user | **Filtered unique index** `UX_TradingSessions_OneActivePerUser` on `UserId` `WHERE [Status]='active'` (tested with 6 simultaneous requests → exactly 1 succeeds) |
| Session state is consistent | `CHECK`: active ⇒ no end time; completed ⇒ end time and duration ≥ 0 |
| Valid trades | `CHECK`: BUY/SELL only, positive prices and size, duration ≥ 0, demo trades have no session |
| Valid check-ins | `CHECK`: phase before/after, mood from the 6 moods, stress 1–5; primary key (SessionId, Phase) |
| Valid coach thresholds | `CHECK` ranges (2–100, 1–240, 2–20, 15–720) |
| Unique email | Unique index on `Users.Email` |
| Relationships | 7 foreign keys; deleting a user cascades to their data. `Trades.SessionId` uses NO ACTION (SQL Server forbids two cascade paths) |

**Migrations:** EF Core migrations (`server/TradeTrack.Api/Data/Migrations`) are the versioned history of the schema, like Alembic in Python. Create one with `dotnet ef migrations add <Name>`; they are applied automatically when the API starts (table `__EFMigrationsHistory` records which ones ran).

---

## 5. How the app is connected to the database (the exact chain)

```
Screen (e.g. Journal "Save Trade")
 → services/journalApi.ts   insertTrade()            (TypeScript)
 → services/apiClient.ts    fetch POST http://localhost:5080/api/trades
                            headers: Authorization: Bearer <JWT>, Content-Type: application/json
 ════════════════ network (HTTP) ════════════════
 → ASP.NET Core middleware: JWT validated → user id = token "sub" claim
 → TradesController.Create  → JournalRules.ValidateTrade (server validation)
 → EF Core: db.Trades.Add(trade); SaveChangesAsync()  → generates a parameterized INSERT
 → Microsoft.Data.SqlClient (pooled connection, TDS protocol, TCP port 1433)
 → SQL Server checks constraints, writes the row, returns the new Id
 ← 201 Created + JSON trade  ← the app refreshes its React Context → every screen updates
```

- **On a phone:** the same chain, but the app calls `http://<laptop Wi-Fi address>:5080`. `services/serverAddress.ts` replaces "localhost" with the address of the laptop that served the app to Expo Go (`Constants.expoConfig.hostUri`), because "localhost" on a phone is the phone itself.
- **Driver:** Microsoft.Data.SqlClient. **ORM:** Entity Framework Core. **Connection string** (development):
  `Server=.;Database=TradeTrackDb;Trusted_Connection=True;TrustServerCertificate=True`. "." = this computer, Windows authentication, no password in the file.
- **Connection pooling:** SqlClient keeps open connections and reuses them, so requests don't pay the connection cost.
- **SQL injection:** impossible through EF Core. It always sends values as **SQL parameters**, never glued into SQL text.
- **Transactions:** register (user + coach settings + 30 demo trades), start session (+ check-in), demo reset.

---

## 6. Security

1. **Passwords:** hashed with PBKDF2 + random salt (`PasswordHasher`). Login errors never reveal whether the email exists.
2. **JWT:** signed with HMAC-SHA256, expires after 7 days. The signing key lives in **.NET user-secrets** (development) or an environment variable (production), never in git.
3. **User isolation:** every query filters by the user id **from the token**, never from the request body. A test proves user B cannot see or delete user A's trades (404).
4. **Validation 3 times:** in the app form, in the API (`JournalRules`), and by SQL Server constraints.
5. **Secrets stay on the server:** Groq key, Gold key, JWT key. They are stored in .NET user-secrets outside the repository (environment variables in production). The app only knows the server URL, and `/health` only says whether a key is set.
6. **AI output not trusted:** strict JSON schema, re-validated on the server and in the app; free text is replaced by server-verified facts.
7. **Errors:** a single handler returns `{ "error": "..." }`; internal details are never sent to the client.

---

## 7. The AI pipeline (`POST /api/analysis`)

1. Market must be on the allow-list (Binance, Kraken, Frankfurter, and Gold through Kraken's hourly PAXG/USD price, labelled as such).
2. **One lock per market:** different markets run in parallel; the same market waits and reuses the result.
3. Cached answer in SQL (`AnalysisCache`) still valid? → return it (**no AI call, no quota used**).
4. Quota from `AiUsage`: per user per day (5), 60 s cooldown per user, global per day (20).
5. Download 100–200 price points (validated: no gaps, no future, not stale; cached in memory, back-off on errors).
6. Calculate RSI(14), SMA(20/50), EMA(20/50), MACD(12,26,9) in C# (tests prove they equal the original TypeScript).
7. Call Groq with a strict JSON schema → keep only **BUY/SELL/WAIT**; the explanation is replaced by **server-verified facts** (anti-hallucination).
8. Save to `AnalysisCache` (15 min for hourly data, 1 h for daily) → return.

**AI coach (`POST /api/coach/ai-advice`):** the server reads the user's own journal from SQL Server (results, emotions, strategies, check-ins, sessions), calculates the statistics itself, and asks the chosen model for friendly habit and mindset advice in a strict JSON format. The card is on the Coach, Analytics and Sessions screens. No buy/sell advice; the numbers on the card come from the server, not the AI.

**Switchable AI provider:** the AI is a setting, not hard-coded. In `appsettings.json`, `Analysis:Provider` is `Groq` (cloud, the default) or `Local` (a model running on this computer through Ollama, `qwen3:8b`, no API key and no cost). Both speak the same OpenAI-compatible API, so the code is the same; only the address and the model change. In the app, two buttons above "Analyze Market" let the user pick the model for each request: if Groq is unavailable, the user switches to the local model. Tested with real local answers: about 5-8 s on the demo laptop (RTX 4070), with Qwen3's thinking step turned off and the model kept loaded.

---

## 8. Scalability

| | **Now (~10 users)** | **10,000 users** | **1,000,000 users** |
|---|---|---|---|
| **API** | 1 instance on a laptop | Deploy to the cloud (Azure App Service / containers), **2+ instances behind a load balancer**, HTTPS | Auto-scaling many instances in several regions; the API is **stateless (JWT)**, so adding servers is easy |
| **Database** | SQL Server Developer on the laptop | Managed SQL (Azure SQL), backups, indexes already on `UserId`/`SessionId`; connection pooling | **Read replicas** for reads, **partition/shard `Trades` by `UserId`**, archive old data |
| **Caching / locks** | In-memory cache + per-market locks inside one process | Move cache + locks to **Redis** (shared by all instances) | Redis cluster + CDN for public data |
| **AI** | Called on demand; 20/day global, 5/user | Paid AI tier, higher limits | **Background job** (hosted service / Hangfire) pre-computes each market every 15 min; users only read the cache |
| **Prices** | Each phone polls the exchanges every 30 s | API endpoint with a 5–10 s shared cache | **WebSocket / SignalR push** from the server |
| **Ops** | Console logs | Central logging + monitoring (Application Insights), rate-limiting middleware | Alerts, load tests, GDPR (mood data is sensitive), queues |

**Key points:**
- The **JWT API is stateless**, so it scales horizontally: you add servers, not bigger servers.
- The **database is the hardest part to scale**, which is why the plan adds caching, read replicas and partitioning by user.
- **AI cost depends on the number of markets, not users:** answers are cached per market, so 8 markets give at most ≈ 480 model calls per day for any number of users.

---

## 9. How to run it

**One click (Windows):** double-click `START-DEMO.cmd` in the repository root (script `scripts/start-demo.ps1`). It checks .NET, Node and the SQL Server service, creates a random JWT signing key on the first run, stops old copies on ports 5080 and 8081, starts the API (window "TradeTrack API") and the web app (window "TradeTrack web app"), and prints the status from `GET /health`.

**Enable the AI:** create a free key at https://console.groq.com/keys (Groq, not xAI "Grok"). Then double-click `SET-GROQ-KEY.cmd` and paste the key into the hidden prompt (script `scripts/set-groq-key.ps1`). The script does three things:
1. It checks the key with Groq (`GET https://api.groq.com/openai/v1/models`) and confirms that `openai/gpt-oss-20b` is available.
2. It saves the key in **.NET user-secrets** as `Analysis:GroqApiKey`. The file is `%APPDATA%\Microsoft\UserSecrets\3b548e8c-8f27-4f98-a994-b72d3f4f10f2\secrets.json`, outside the repository, so the key can never be committed.
3. The API reads its AI settings through `IOptionsMonitor<AnalysisOptions>`, so a running API starts using the key immediately, without a restart. `GET /health` then reports `"aiKey": "set"` (it never shows the key itself).

**Optional gold history chart:** create a free key at https://gold-api.com, then double-click `SET-GOLD-KEY.cmd` (same safe flow, saved as `Analysis:GoldApiKey`).

**On a phone (Expo Go, same Wi-Fi):** run `PHONE-FIREWALL.cmd` once (administrator approval; allows TCP 5080 and 8081 from the local subnet only), then `PHONE-MODE.cmd` instead of `START-DEMO.cmd`. It starts the API with the `lan` launch profile (`http://*:5080`) and puts the laptop's Wi-Fi address into Expo's QR code; scan it with Expo Go (Android) or the Camera app (iPhone). If the network blocks phone-to-laptop traffic, connect the laptop to the phone's hotspot and start phone mode again.

Manual commands (what the scripts do):
```powershell
# 1. Backend (needs .NET 10 SDK + SQL Server running). Creates/updates TradeTrackDb automatically.
cd C:\Student\TradeTracker\TradeTracker\server\TradeTrack.Api
dotnet run --launch-profile http          # API on http://localhost:5080  ·  Swagger: http://localhost:5080/swagger
dotnet user-secrets set "Analysis:GroqApiKey" "<your key>"   # same result as SET-GROQ-KEY.cmd, but the key is visible

# 2. App (second terminal)
cd C:\Student\TradeTracker\TradeTracker
npm run web                               # web app on http://localhost:8081

# 3. Tests
cd C:\Student\TradeTracker\TradeTracker\server; dotnet test      # 28 backend tests (uses TradeTrackDb_Tests)
cd C:\Student\TradeTracker\TradeTracker; npm test                # 70 app tests
```

Presentation-day checklist: `docs/presentation/DEMO-CHECKLIST.md`.

---

## 10. One-minute story for the presentation

> "TradeTrack is a trading journal that helps traders avoid emotional 'tilt'. It's a three-tier system.
> **The client** is a React Native and Expo app in TypeScript that runs on Android, iPhone and the web.
> **The backend** is our own C# ASP.NET Core Web API: controllers, a service layer and Entity Framework Core.
> **The database** is Microsoft SQL Server with 8 tables, foreign keys, CHECK constraints and a filtered unique index that guarantees one active session per user.
> Users log in with JWT, and passwords are hashed. Every request is checked against the token, so users can only see their own data.
> For AI, the server downloads market history, calculates RSI, moving averages and MACD, asks the Groq model for buy, sell or wait, keeps only verified facts, and caches the answer per market in SQL Server.
> To scale, the API is stateless: we add instances behind a load balancer, move the cache to Redis, add read replicas and partition the trades by user, and pre-compute the AI in a background job."
