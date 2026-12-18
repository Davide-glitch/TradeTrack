# TradeTrack: Scalability (Now → 10,000 users → 1,000,000 users)

The assignment asks: *how does the current architecture handle more users, what must change, and why?*

**The 20-second answer:**
> Personal data already scales perfectly, because every user's SQLite database is on their own phone: 1 user or 1 million, the server does no extra work. Market prices also mostly scale, because each phone calls the public APIs itself. **The bottleneck is the AI backend**: one single global Durable Object, a shared access code, and a 20-calls-per-day free quota. At 10,000 users we add real accounts, per-user limits, one Durable Object per market and a paid AI tier. At 1 million users we stop calling the AI per request: we pre-compute each market's analysis on a schedule and serve it from cache, stream prices from our backend, and add optional cloud backup.

---

## 1. What the system does today, measured from the code

| Part | Current behaviour (file) | Load it creates |
|---|---|---|
| Journal, sessions, coach | Local SQLite on each phone (`db/database.ts`) | **0 server requests** |
| Crypto prices | Each phone calls Binance **or** Kraken: 4 requests every 30 s while the Agent screen is open (`services/marketFeed.ts`) | ~8 requests/min per active user, sent **directly to the exchange** |
| Gold spot | Every 30 s while open (`hooks/useReferenceMarket.ts`) | ~2 requests/min per active user to Gold-API |
| Forex | Every hour while open; history reused for 1 h | Very low |
| AI analysis | `POST /v1/analysis` → **one global** Durable Object `MarketAnalysis` (`idFromName('global-free-analysis-v1')`) | Max **20 model calls/day for everybody**, 60 s between calls, **only one request processed at a time** (`busy` flag → others get HTTP 429) |
| AI answer cache | One cached answer **per market**, valid 15 min (hourly crypto) or 1 h (daily forex) | Many users asking about the same market share one answer |
| Gold history | One global Durable Object, max 1 upstream call/hour, 24 h cache | Constant, independent of users |
| Authentication | **One shared demo access code** for everyone | No per-user identity or limit |
| Monitoring | `"observability": { "enabled": false }` in `wrangler.jsonc` | We would not see failures |
| On the phone | `JournalProvider` loads **all** trades, sessions and check-ins on every screen focus | Grows with the number of trades **per user** |

### The key calculation (AI cost does not grow with users)
AI answers are cached **per market**, and there are 8 analyzable markets: 2 Binance, 2 Kraken (expire after 15 min) and 4 Forex (expire after 1 h).

- Crypto: 4 markets × 4 refreshes/hour × 24 h = **384** calls/day
- Forex: 4 markets × 1 refresh/hour × 24 h = **96** calls/day
- **Maximum ≈ 480 model calls per day, whether we have 10 users or 1,000,000.**
- (The app currently shows the AI panel for 6 of these 8 markets, Kraken ×2 + Forex ×4, so today's real ceiling is 2 × 96 + 96 = **288**/day. The backend also accepts the 2 Binance markets.)

So the AI cost is driven by the **number of markets, not users**. Today the 20/day quota and the one-at-a-time lock are what stop it scaling, not the AI cost.

---

## 2. Level 1: NOW (team + teacher, about 10 users)

```
 Phone (SQLite) ──HTTPS──► Binance / Kraken / Frankfurter / Gold-API      (direct, no keys)
      └─────────HTTPS + shared access code──► Cloudflare Worker ──► 1 global Durable Object ──► Groq (free)
```

| Works well | Limits |
|---|---|
| Offline journal, instant, private | AI: 20 calls/day **total**, one at a time; the 2nd simultaneous user gets "retry shortly" |
| Free: Cloudflare free plan, free public APIs, Groq free tier | Shared access code: if leaked, anyone can use the quota |
| Backend has no server to maintain | No accounts, so no backup: a lost phone means lost journal |
| | Binance may block requests from some countries/data centers (HTTP 451/403) |
| | Logging is turned off |

**Verdict:** right-sized for a university demo. Nothing needs to change at this size.

---

## 3. Level 2: 10,000 users

### What still works without changes
- **Personal data:** 10,000 phones = 10,000 independent SQLite files. The server does nothing for it.
- **Cloudflare Workers** scale automatically; no servers to add.

### What breaks, and the fix

| Problem at 10k | Why it breaks | Change | Why this change |
|---|---|---|---|
| **AI quota 20/day for everyone** | 10k users share 20 answers a day | Paid Groq tier (or Cloudflare Workers AI), quota ~500/day (see the calculation above) | Cost stays bounded by markets, not users |
| **One global Durable Object + `busy` lock** | Every AI request in the world waits in one line; concurrent users get 429 | **One Durable Object per market** (`idFromName(source + pair)`), and serve cached answers **before** taking the lock | 8 objects work in parallel; cache hits never wait |
| **Shared access code** | No per-user limits; one leaked code abuses everything | **Real user accounts** (Firebase Auth / Clerk / Supabase Auth) → the app sends a signed **JWT token**; the Worker verifies it | Know who the user is, limit each user, revoke abusers |
| **No per-user limit** | One user could use the whole AI quota | **Per-user rate limit** (e.g. 10 analyses/day) stored in a Durable Object per user, or Cloudflare's rate-limiting feature | Fairness and cost control |
| **Each phone polls the exchanges** | 10k active users ≈ 80,000 requests/min to Binance from phones, with no control or caching (each phone has its own IP, so it usually still works) | Add `GET /v1/prices` on the Worker with a **5–10 s cache** (Cloudflare Cache API / KV) | Upstream calls drop to a handful per 10 s, whatever the number of users; one place to handle blocks and errors |
| **No monitoring** | We cannot see errors or load | Turn on Workers observability/logs + crash reporting in the app (e.g. Sentry) | You cannot scale what you cannot measure |
| **Data loss on lost phone** | Users now expect backup | **Optional cloud backup**: accounts + **Cloudflare D1** or **Supabase/Postgres**, syncing in the background | Keep offline-first, add safety |
| **Distribution** | Sideloading an APK doesn't work for 10k people | Google Play / App Store via EAS Submit; **EAS Update** for over-the-air fixes | Real distribution and fast bug fixes |

```
 Phone (SQLite, offline-first) ── login ──► Auth provider (JWT)
    │                                  ┌──► DO per market (8) ── cache ──► Groq paid / Workers AI
    └── HTTPS + JWT ──► Cloudflare Worker ┼──► DO per user (rate limit)
                                       ├──► /v1/prices cache (5–10 s) ──► Binance / Kraken / ...
                                       └──► D1 / Postgres (optional backup)
```

---

## 4. Level 3: 1,000,000 users

### What still works
- **Local SQLite**: still zero server load for the journal. This is the biggest scalability win of the design.
- **Cloudflare Workers**: built for this scale (Cloudflare serves a large share of all internet traffic).

### What must change, and why

| Area | Change | Why |
|---|---|---|
| **AI** | **Pre-compute** every market's analysis on a schedule (**Cron Trigger** every 15 min / hourly), store it in KV/cache, and users only **read** it (`GET /v1/analysis/:market`) | 1M users must never trigger the model directly. Cost stays ~480 calls/day; reads are cached at the edge (milliseconds) |
| **AI reliability** | **Second provider** as fallback (Groq → Cloudflare Workers AI) | One provider outage must not break the feature |
| **Prices** | **Push live prices** with WebSockets from a Durable Object per market (one upstream connection fans out to many users) instead of every phone polling | 1M phones × 4 requests every 30 s ≈ 133,000 requests/second if all have the screen open; push sends only changes |
| **Cloud backup / sync** | **Postgres** (managed, e.g. Neon/Supabase/RDS) **partitioned by `user_id`** with read replicas, or one D1 database per user group | ~1M users × 5,000 trades × ~300 bytes ≈ **1.5 TB**; partitioning keeps queries fast. Sync handles conflicts (last-write-wins per row + timestamps) |
| **On the phone** | Load trades **in pages** and compute totals **with SQL** (`SUM`, `COUNT`) instead of loading every row into memory | Heavy users with years of trades would otherwise get slow screens |
| **Notifications** | Push notifications (Expo Notifications / FCM / APNs) for break reminders and alerts | Engagement without the app open |
| **Security and law** | GDPR: mood and stress data is **sensitive personal data**: encryption, consent, data export/delete, EU data residency | Legal requirement at this size |
| **Operations** | Load testing, alerts, staged rollouts (EAS Update channels), on-call | Problems affect a million people |
| **Cost control** | Paid plans: Cloudflare Workers paid, AI paid tier, database | Free tiers end long before 1M users |

```
                         ┌──────── Cron (every 15 min) ──► AI providers (Groq + Workers AI fallback)
                         │                                  └──► KV / edge cache: analysis per market
 1M phones (SQLite) ─────┼──► Cloudflare edge: GET cached analysis (ms), auth (JWT), per-user limits
   offline-first         ├──► WebSocket: DO per market ──► 1 upstream feed ──► Binance / Kraken / ...
                         └──► Sync API ──► Postgres (partitioned by user_id) + read replicas
```

---

## 5. Summary table (put this on the A3 sheet)

| | **Now (~10)** | **10,000** | **1,000,000** |
|---|---|---|---|
| **Personal data** | SQLite on phone ✅ | Same ✅ + optional backup (D1/Postgres) | Same ✅ + Postgres partitioned by user, sync |
| **Prices** | Phone → exchange every 30 s | Worker cache 5–10 s | WebSocket push per market |
| **AI** | 1 global DO, 20/day, shared code | DO per market, paid tier, user accounts + JWT, per-user limit | Pre-computed by Cron, read from edge cache, 2 providers |
| **Auth** | Shared demo code | Real accounts (JWT) | Same + abuse protection |
| **Ops** | Logs off | Logs + crash reporting, Play Store | Load tests, alerts, GDPR, staged rollouts |
| **Cost** | Free | Low (paid AI ~ bounded by markets) | Paid plans, still bounded AI cost |

**Closing sentence for the presentation:**
> Our architecture is already scalable where it matters most: user data never touches a server. To grow, we only need to evolve the thin backend from "one global object with a shared code" to "per-market objects, real accounts and pre-computed cached AI", and none of these changes touch the user's local data.
