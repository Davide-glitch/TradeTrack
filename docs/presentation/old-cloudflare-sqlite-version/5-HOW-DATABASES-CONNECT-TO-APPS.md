# How Databases Are Connected to Applications

### Part A: the general answer (any app) · Part B: exactly how TradeTrack does it

---

# PART A: HOW DATABASES ARE CONNECTED TO APPS IN GENERAL

## A1. What "connecting an app to a database" actually means

A database (DB) is a program whose only job is to **store data safely and answer questions about it**. An application cannot "touch" the data directly. It has to **talk to the database program** and ask it to read or write.

To do that, every connection needs the same five things:

| # | Ingredient | Meaning | Example |
|---|---|---|---|
| 1 | **Location** | Where the DB is | `localhost:5432`, `db.mycompany.com`, or a **file path** like `tradetrack.db` |
| 2 | **Channel / transport** | How the bytes travel | TCP network socket, HTTPS, or a plain function call inside the same process |
| 3 | **Protocol / language** | What the messages look like | SQL text sent over PostgreSQL's wire protocol; JSON over HTTP; C function calls |
| 4 | **Driver / client library** | Code inside the app that speaks that protocol | JDBC driver (Java), `pg` (Node.js), `psycopg` (Python), `expo-sqlite` (React Native) |
| 5 | **Credentials + permissions** | Proof the app is allowed in | user/password, API key, token. **None** for an embedded file DB (the operating system protects the file instead) |

These five are usually written together as a **connection string**:

```
postgresql://app_user:S3cret@db.mycompany.com:5432/shop?sslmode=require
└── driver ─┘ └─ credentials ┘└──── location ────┘└port┘└ DB ┘└ options ┘
```

## A2. The life of one query (any SQL database)

```
 APPLICATION CODE                 DRIVER                     NETWORK / IPC              DATABASE ENGINE
 ────────────────                 ──────                     ─────────────              ───────────────
 db.query("SELECT * FROM          1. take a connection       3. bytes travel            4. parse SQL
   trades WHERE id = ?", [31])       from the pool              (TCP/TLS, or a           5. plan: use an index?
                                  2. encode SQL + params        function call            6. read pages from disk
                                     into the protocol          for embedded DBs)        7. build result rows
                                                                                          │
 rows → objects in memory  ◄──── 9. decode rows into  ◄──── 8. bytes travel back ◄───────┘
 → shown on screen                  language objects
```

## A3. The five common architectures

### Architecture 1: Direct client-server (two-tier)
```
 ┌──────────────┐    driver over TCP 5432 / 3306 / 1433     ┌─────────────────────────┐
 │ Desktop app  │ ────────────────────────────────────────► │ PostgreSQL / MySQL /    │
 │ or back-end  │ ◄──────────────────────────────────────── │ SQL Server / Oracle     │
 └──────────────┘          SQL in, rows out                 └─────────────────────────┘
```
* Used by **server programs** (APIs, websites' back ends) and old-style internal desktop apps.
* The app opens a **TCP connection**, logs in, and sends SQL.
* Opening a connection is slow (network handshake, TLS, authentication), so apps keep a **connection pool**, a set of already-open connections that are reused.

### Architecture 2: Three-tier with an API in the middle (most web and mobile apps)
```
 ┌───────────┐  HTTPS  REST/GraphQL   ┌──────────────────┐  driver / ORM  ┌──────────────┐
 │ Mobile app│ ─────────────────────► │ Back-end server  │ ─────────────► │  Database    │
 │ or browser│ ◄───────── JSON ────── │ (Node, Java, …)  │ ◄───── rows ── │  server      │
 └───────────┘                        └──────────────────┘                └──────────────┘
   no DB password                      holds the DB password,               only reachable
   inside the app                      checks permissions,                  from the back end
                                       validates input
```
* **Phones and browsers almost never connect to a server database directly.** Anyone can unpack an app (APK) and read a password hidden inside it. Exposing the DB to the internet is also dangerous, and thousands of phones each holding a connection would overload it.
* The app calls an **API** (for example `POST /orders`), and the **back end** is the only thing that talks to the DB.
* The back end often uses an **ORM** (Object-Relational Mapper: Prisma, Hibernate, Entity Framework, SQLAlchemy), which turns objects into SQL automatically.

### Architecture 3: Embedded / local database (inside the app)
```
 ┌──────────────────────────────────────────────┐
 │ App process                                  │
 │   app code ──function call──► SQLite library │──► file on the device's disk
 └──────────────────────────────────────────────┘
```
* The DB is **a library compiled into the app**, not a separate server. "Connecting" means **opening a file**.
* No network, no username or password. The operating system's file permissions (the app sandbox) protect the data.
* Examples: **SQLite** (every Android and iOS phone has it), Realm, IndexedDB (in browsers), LevelDB.
* Perfect for **offline apps, private data, caches**. Not suitable for data shared between many users.

### Architecture 4: Backend-as-a-Service (BaaS)
```
 ┌──────────┐   vendor SDK (HTTPS / WebSocket)  ┌──────────────────────────────────────┐
 │  App     │ ─────────────────────────────────►│ Firebase Firestore / Supabase / AWS  │
 │          │ ◄──── live updates ────────────── │ Amplify: managed DB + security rules │
 └──────────┘                                   └──────────────────────────────────────┘
```
* The vendor hosts the DB **and** the API. The app uses the vendor's SDK.
* Security comes from **rules** ("a user can only read their own documents") plus login tokens.

### Architecture 5: Offline-first with sync
```
 App ─► local DB (SQLite) ──sync engine──► server DB
```
* The app always reads and writes the local DB (fast, works offline). A background process synchronizes changes with the server and resolves conflicts (examples: WatermelonDB, PowerSync, Realm Sync, CouchDB/PouchDB).

### Summary table

| Architecture | Where is the DB? | How the app reaches it | Typical use |
|---|---|---|---|
| 1. Direct client-server | Separate server | Driver over TCP | Back-end services, internal tools |
| 2. Three-tier (API) | Separate server, private | HTTPS API → back end → driver | Most web/mobile apps with accounts |
| 3. Embedded | Inside the app (a file) | In-process function calls | Offline/personal apps, caches |
| 4. BaaS | Vendor's cloud | Vendor SDK | Fast prototypes, real-time apps |
| 5. Offline-first sync | Both | Local calls + background sync | Field apps, note apps |

## A4. Concepts every developer must know about DB connections

| Concept | What it is | Why it matters |
|---|---|---|
| **Driver** | Library that speaks the DB's protocol | Without it the app cannot talk to the DB |
| **Connection pool** | Reusable open connections | Opening connections is expensive; servers limit how many they accept |
| **SQL** | Structured Query Language: `SELECT`, `INSERT`, `UPDATE`, `DELETE`, `CREATE TABLE` | The standard language of relational DBs |
| **Parameterized query** | `WHERE id = ?` with the value sent separately | **Prevents SQL injection**, the #1 classic DB attack |
| **Transaction / ACID** | A group of statements that all succeed or all fail (Atomic, Consistent, Isolated, Durable) | Data never ends up half-saved |
| **Schema** | Tables, columns, types, keys | The structure of the data |
| **Primary key (PK) / Foreign key (FK)** | Unique row ID / column pointing to another table's PK | Relationships and integrity |
| **Constraints** | `NOT NULL`, `CHECK`, `UNIQUE` | The DB itself refuses bad data |
| **Index** | Lookup structure on a column | Fast searches |
| **Migration** | Versioned script that changes the schema (add a column, a table) | Existing users' data survives app updates |
| **Async I/O** | Queries run without freezing the UI | A phone's UI thread must never wait on disk or network |
| **ORM vs raw SQL** | Automatic object↔table mapping vs hand-written SQL | ORM is convenient; raw SQL gives full control |
| **Secrets management** | Passwords and keys in server environment variables, never in client code | Anything shipped inside an app can be extracted |
| **TLS / HTTPS** | Encryption in transit | Nobody on the network can read or change the data |

### SQL injection in one picture
```
BAD (string glued together):   "SELECT * FROM users WHERE name = '" + input + "'"
  input = ' OR '1'='1          → SELECT * FROM users WHERE name = '' OR '1'='1'   ← returns EVERY user

GOOD (parameterized):          "SELECT * FROM users WHERE name = ?"   params: [input]
  the DB treats the input purely as a value, never as SQL code
```

---

# PART B: HOW TRADETRACK CONNECTS TO ITS DATABASES

## B1. Short answer for the teacher

> TradeTrack uses **Architecture 3 (embedded database)** for all of the user's data: an **SQLite** database file named `tradetrack.db`, opened on the device through the **`expo-sqlite`** library. There is **no network, no server and no password** between the app and its data. It is one file inside the app's private storage, reached through direct function calls. All database code is in **one file, `db/database.ts`**, the "data-access layer". It opens one shared connection, runs every operation through a queue, upgrades the schema with versioned **migrations**, validates data, and uses only **parameterized SQL**.
>
> Separately, the optional **AI feature** follows **Architecture 2 (three-tier)**: the app calls an HTTPS API on a **Cloudflare Worker**. That Worker uses **Durable Object storage** (Cloudflare's SQLite-backed key/value store) as a server-side cache and rate-limit counter. **No personal data is ever sent there.**

## B2. The complete connection chain, layer by layer

### On Android (the APK)
```
 ┌───────────────────────────────────────────────────────────────────────────────┐
 │ 1. Screen           src/app/(tabs)/journal.tsx  — "Save Trade" pressed        │
 │ 2. Component        components/TradeEditor.tsx  → insertTrade(input)          │
 │ 3. Data-access      db/database.ts  → validate → queue → runAsync(SQL, [?..]) │
 ├────────────────────────────── JavaScript ends here ───────────────────────────┤
 │ 4. expo-sqlite JS   NativeDatabase.runAsync()                                 │
 │ 5. Expo Modules     JSI bridge: JavaScript calls native code directly         │
 │ 6. Kotlin           expo/modules/sqlite/NativeDatabase.kt, NativeStatement.kt │
 │ 7. JNI → C++        `external fun sqlite3_...` → C++ binding                  │
 │ 8. SQLite C library compiled INTO the app (node_modules/expo-sqlite/vendor/   │
 │                     sqlite3), not the phone's system copy                     │
 │ 9. File system      /data/data/com.alaa.tradetrack/files/SQLite/tradetrack.db │
 │                     (+ temporary tradetrack.db-journal file during writes)    │
 └───────────────────────────────────────────────────────────────────────────────┘
   Protection: Android's app sandbox. Only the app's own Linux user can read that
   folder. No password is needed because no other app can reach the file.
   Uninstalling the app deletes the folder, so the data is deleted too.
```

### On the Web (`npx expo start --web`)
```
 ┌────────────────────────────────────────────────────────────────────────────────┐
 │ 1-3. Same screens, same db/database.ts, same SQL (one code base!)              │
 │ 4. expo-sqlite web module (web/SQLiteModule.ts)                                │
 │ 5. Web Worker (web/worker.ts): a background thread so the page never freezes   │
 │ 6. wa-sqlite: the SQLite C code compiled to WebAssembly (.wasm)                │
 │ 7. AccessHandlePoolVFS: SQLite's "virtual file system" adapter                 │
 │ 8. OPFS (Origin Private File System): private browser storage per website      │
 │    → verified live: folder "expo-sqlite/" with the database pages (≈45 KB)     │
 └────────────────────────────────────────────────────────────────────────────────┘
   Main thread ⇄ worker communicate with SharedArrayBuffer + Atomics (synchronous
   messaging). Browsers allow SharedArrayBuffer ONLY on "cross-origin isolated"
   pages, which is why metro.config.js adds two HTTP headers:
       Cross-Origin-Opener-Policy:   same-origin
       Cross-Origin-Embedder-Policy: require-corp
   and registers .wasm files as assets. Without them the web app could not open SQLite.
```

```mermaid
flowchart TB
  S["Screen / component"] --> D["db/database.ts<br/>(validate, queue, SQL with ?)"]
  D --> X["expo-sqlite JS API"]
  X -->|Android / iOS| N["Kotlin / Swift + JNI + C++"] --> C["SQLite C library"] --> F[("files/SQLite/tradetrack.db")]
  X -->|Web| W["Web Worker"] --> WA["wa-sqlite (WebAssembly)"] --> O[("OPFS: expo-sqlite/")]
```

## B3. Opening the connection: the actual code

```ts
// db/database.ts
import * as SQLite from 'expo-sqlite';

// ONE shared "runtime" object for the whole app, stored on globalThis so that
// Fast Refresh (hot reload while coding) does not open a second connection.
const runtime = globalThis.__tradeTrackDatabaseV2 ??= { operations: Promise.resolve() };

async function initialize() {
  runtime.db = await SQLite.openDatabaseAsync('tradetrack.db'); // ← THE CONNECTION
  await runtime.db.execAsync('PRAGMA foreign_keys = ON');       // ← enforce FKs
  await runtime.db.withTransactionAsync(async () => { /* create tables + migrations */ });
}
```

* `openDatabaseAsync('tradetrack.db')` **is the "connection"**. If the file does not exist, SQLite creates it. There is no host, port, user or password, just a file name.
* `PRAGMA foreign_keys = ON` is required because SQLite does **not** check foreign keys unless asked, per connection.
* `initDatabase()` keeps the start-up work in a **single Promise**, so even if 5 screens ask at once, the database is opened and migrated **only once**.
* The root layout `src/app/_layout.tsx` **waits for `initDatabase()`** before showing any screen. The splash screen and "Loading TradeTrack…" text stay up until the DB is ready, and if opening fails, the error screen is shown.

## B4. The operation queue (how concurrency is handled)

```ts
function queued<T>(operation: () => Promise<T>): Promise<T> {
  const result = runtime.operations.then(operation);   // wait for the previous one
  runtime.operations = result.catch(() => undefined);  // a failure must not block the queue
  return result;
}
```

A server database handles many clients with a connection pool and locks. TradeTrack has **one connection**, so it runs operations **one after another** in a promise chain. This guarantees that:
* a read never runs in the middle of another operation's transaction;
* it works on the web too, where exclusive transactions are not available;
* one failed write does not freeze all later operations (tested in `tests/regressions.cjs`).

## B5. Schema and migrations (how the DB structure evolves safely)

SQLite stores a free integer called **`PRAGMA user_version`** inside the file. TradeTrack uses it as the **schema version number**:

```
 version 0  (brand-new file)  → CREATE TABLE trades … → table empty? → insert 30 demo trades
 version 1  (original app)    → trades only
 version 2                    → + sessions table, + one_active_session unique index,
                                + trades.session_id (FK), + trades.timestamp, + index
 version 3  (current)         → + session_check_ins, coach_preferences, coach_session_state
 version > 3                  → STOP with an error: "saved by a newer version of TradeTrack"
                                (prevents an old app from damaging a newer database)
```

* Everything runs **inside one transaction** (`withTransactionAsync`). If the phone dies halfway, SQLite **rolls back** and nothing is half-migrated (tested: "an interrupted version-one migration rolls back…").
* `CREATE TABLE IF NOT EXISTS` and `PRAGMA table_info(trades)` (column check before `ALTER TABLE … ADD COLUMN`) make the migration **idempotent**: it is safe to run again.
* Existing trades, IDs and values are **never deleted or rewritten** by a migration.

### The schema (5 tables)

```mermaid
erDiagram
    sessions ||--o{ trades : "session_id"
    sessions ||--o{ session_check_ins : "before / after"
    sessions ||--o| coach_session_state : "break / dismissed"
    sessions { INTEGER id PK
      TEXT start_time
      TEXT end_time
      REAL duration
      TEXT status }
    trades { INTEGER id PK
      TEXT instrument
      TEXT direction
      REAL entryPrice
      REAL exitPrice
      REAL positionSize
      REAL pnl
      TEXT strategy
      TEXT emotion
      TEXT tradeDate
      TEXT notes
      INTEGER isDemo
      INTEGER session_id FK
      TEXT timestamp }
    session_check_ins { INTEGER session_id PK
      TEXT phase PK
      TEXT mood
      INTEGER stress
      TEXT notes
      TEXT recorded_at }
    coach_session_state { INTEGER session_id PK
      TEXT dismissed_key
      TEXT break_until }
    coach_preferences { INTEGER id PK
      TEXT value }
```

Integrity rules **enforced by the database itself** (not only by the app):

| Rule | SQL that enforces it |
|---|---|
| Only one active session at a time | `CREATE UNIQUE INDEX one_active_session ON sessions(status) WHERE status = 'active'` (partial unique index) |
| An active session has no end; a completed one has end ≥ 0 | `CHECK ((status='active' AND end_time IS NULL AND duration IS NULL) OR (status='completed' AND end_time IS NOT NULL AND duration >= 0))` |
| A trade can only point to a real session | `session_id INTEGER REFERENCES sessions(id)` + `PRAGMA foreign_keys = ON` |
| Stress is 1–5, mood from a fixed list | `CHECK (stress BETWEEN 1 AND 5)`, `CHECK (mood IN (...))` |
| One before and one after check-in per session | `PRIMARY KEY (session_id, phase)` |
| Exactly one preferences row | `id INTEGER PRIMARY KEY CHECK (id = 1)` |
| Fast "trades of session X" lookup | `CREATE INDEX trades_session_id ON trades(session_id)` |

## B6. Every database operation (CRUD) and who uses it

| Function (`db/database.ts`) | SQL it runs | Called from |
|---|---|---|
| `initDatabase()` | `CREATE TABLE …`, `ALTER TABLE …`, `PRAGMA …` | `src/app/_layout.tsx` and before every operation |
| `getAllTrades()` | `SELECT * FROM trades ORDER BY tradeDate DESC, COALESCE(timestamp, tradeDate) DESC, id DESC` | `JournalProvider` |
| `insertTrade(t)` | `SELECT … WHERE status='active'` then `INSERT INTO trades (15 columns) VALUES (?,…,?)` | `TradeEditor` |
| `updateTrade(id, t)` | `SELECT … WHERE id = ?` then `UPDATE trades SET … WHERE id=?` | `TradeEditor` (edit) |
| `deleteTradeById(id)` | `DELETE FROM trades WHERE id = ?` | `journal.tsx` (2-tap confirm) |
| `resetToDemoTrades()` | transaction: `DELETE FROM trades WHERE isDemo = 1` + 30 `INSERT`s | Dashboard (demo mode) |
| `getSessions()` | `SELECT * FROM sessions ORDER BY start_time DESC, id DESC` | `JournalProvider` |
| `startSession(checkIn?)` | transaction: check no active → `INSERT INTO sessions` → `INSERT INTO session_check_ins` (uses `lastInsertRowId`) | `sessions.tsx` |
| `endSession(id)` | `UPDATE sessions SET end_time=?, duration=?, status='completed' WHERE id=? AND status='active'` | `sessions.tsx` |
| `savePostSessionCheckIn()` | `INSERT INTO session_check_ins … 'after'` | Sessions, Coach, Session details |
| `getCheckIns()` | `SELECT * FROM session_check_ins ORDER BY recorded_at DESC` | `JournalProvider` |
| `getCoachPreferences()` / `saveCoachPreferences()` | `SELECT value … WHERE id=1` / `INSERT … ON CONFLICT(id) DO UPDATE` (UPSERT, JSON text) | `JournalProvider` / `coach.tsx` |
| `getCoachSessionStates()` / `saveCoachSessionState()` | `SELECT *` / UPSERT on `session_id` | `JournalProvider` / `CoachUI` |

**Every value from the user is passed with `?` placeholders**, for example:
```ts
await runtime.db.runAsync('DELETE FROM trades WHERE id = ?', [id]);
```
This is the parameterized-query protection from section A4.

The expo-sqlite methods used:
* `execAsync(sql)`: run one or more statements, no result (schema creation)
* `runAsync(sql, params)`: INSERT/UPDATE/DELETE; returns `lastInsertRowId` and `changes`
* `getFirstAsync<T>(sql, params)`: first row or `null`
* `getAllAsync<T>(sql, params)`: all rows as typed JavaScript objects
* `withTransactionAsync(fn)`: `BEGIN` … `COMMIT`, or `ROLLBACK` on error

## B7. Validation: three layers of defense

```
  User types "abc" as a price
        │
  ① UI  (TradeEditor.tsx)    parsePnl(), positive numbers, date format → error message in the form
        │
  ② Data-access layer        validateTrade(), validateTimestamp(): finite numbers, BUY/SELL only,
     (database.ts)            demo rows read-only, an active session required, time inside session
        │
  ③ Database engine          NOT NULL, CHECK, UNIQUE, FOREIGN KEY → SQLite refuses the write
```

## B8. How the data gets from the database to the screen

```mermaid
sequenceDiagram
    autonumber
    actor U as Trader
    participant L as _layout.tsx
    participant DB as db/database.ts
    participant S as SQLite (tradetrack.db)
    participant P as JournalProvider (Context)
    participant J as Journal screen
    participant E as TradeEditor

    U->>L: opens app
    L->>DB: initDatabase()
    DB->>S: openDatabaseAsync, PRAGMA, CREATE/ALTER (transaction)
    S-->>DB: ready (user_version = 3)
    L->>P: render JournalProvider
    P->>DB: Promise.all(getAllTrades, getSessions, getCheckIns, getCoachPreferences, getCoachSessionStates)
    DB->>S: 5 SELECTs (through the queue)
    S-->>DB: rows
    DB-->>P: typed arrays
    P-->>J: context value (trades filtered by My trades or Demo)
    U->>E: fills form, presses Save Trade
    E->>DB: insertTrade(input)
    DB->>S: SELECT active session, INSERT INTO trades VALUES (?, ..., ?)
    S-->>DB: OK (new id)
    E->>P: refresh()
    P->>DB: re-read everything
    DB-->>P: new rows
    P-->>J: re-render: new trade visible on every screen
```

* **`JournalProvider`** (React Context) is the app's **single source of truth in memory**. Screens never query SQLite themselves.
* **`useTrades()`** calls `refresh()` every time a screen gets **focus**, and `JournalProvider` also refreshes when the app returns to the **foreground** (`AppState`).
* Statistics (P/L, win rate, session totals) are **calculated from the rows** (`utils/statistics.ts`), never stored twice. Editing a trade therefore updates every statistic automatically.

## B9. The second "database": Cloudflare Durable Object storage (backend)

```
 App ──HTTPS POST /v1/analysis (Bearer access code)──► Cloudflare Worker
                                                         │ idFromName('global-free-analysis-v1')
                                                         ▼
                                              Durable Object "MarketAnalysis"
                                                state.storage.get / put   ◄── the DB connection
                                                         │
                                         SQLite-backed storage on Cloudflare
                                         (wrangler.jsonc: "new_sqlite_classes")
```

| Key stored | Contents | Purpose |
|---|---|---|
| `proposal:<source>:<pair>` | last valid AI proposal | cache: same answer for 15 min (hourly) / 1 h (daily) |
| `quota` | `{date, calls, nextAttempt}` | max **20 AI calls per day**, 60 s between calls |
| `history:v1:<source>:<pair>` | 100–200 validated price observations | do not re-download history for every request |
| `history-provider:v1:<source>` | failures, retryAt | exponential back-off when a provider fails |
| `daily` / `nextAttempt` (GoldHistory object) | gold daily averages, next allowed call | max 1 upstream call per hour, 24 h cache |

* A **Durable Object** is a single global instance with its own private storage. Because only one instance exists, the quota counter is correct worldwide, with no race conditions.
* Here the "connection" is the `state.storage` object that Cloudflare gives the class. There is no connection string; the platform binds it (configured in `wrangler.jsonc`).
* Secret keys (`GROQ_API_KEY`, `AI_ACCESS_CODE`, `GOLD_API_KEY`) are **Cloudflare secrets** (environment variables), never in the app. The app only knows the public URL `EXPO_PUBLIC_MARKET_BACKEND_URL`.
* **Only public market data and AI results are stored here**, never trades or feelings.

## B10. Why this design was chosen (and its trade-offs)

| ✅ Advantages of local SQLite | ⚠️ Trade-offs |
|---|---|
| Works **offline**, instant (no network latency) | No automatic **backup**: uninstalling deletes the data |
| **Private**: trading results and feelings never leave the phone | No **sync** between a user's phone and computer |
| No server to pay for or secure, no accounts, no passwords | Cannot share data between users |
| Full SQL: joins, constraints, transactions, indexes | Schema upgrades must be shipped inside the app (migrations) |
| One code base for Android, iOS and Web | Web needs special headers (COOP/COEP) and a modern browser |

**How it could be extended:** add a back-end API with PostgreSQL plus user login (Architecture 2), or a sync engine (Architecture 5), so users get cloud backup. The current data-access layer is the only file that would need to change, which is the benefit of keeping all DB code in one layer.

## B11. How the database is tested

`tests/regressions.cjs` uses Node's built-in **`node:sqlite`** (`new DatabaseSync(':memory:')`) to create a **real SQLite database in memory**, wraps it in an object that looks like expo-sqlite, and runs the real `db/database.ts` against it. The tests cover migrations, rollback after interruption, refusing newer versions, the one-active-session rule, check-in atomicity, the queue after failures, and Fast Refresh. Result: **116/116 tests pass**.

---

# PART C: QUESTIONS THE TEACHER MAY ASK

**Q: Where is the database?**
A: Inside the device. On Android it is the file `/data/data/com.alaa.tradetrack/files/SQLite/tradetrack.db`; on the web it is in the browser's private OPFS storage. A Cloudflare backend stores only an AI cache and quotas.

**Q: How does the app connect to it? Where is the connection string?**
A: There is no connection string, because SQLite is embedded: `SQLite.openDatabaseAsync('tradetrack.db')` opens the file through the `expo-sqlite` native module (JSI → Kotlin → JNI → C SQLite library). It is a function call inside the same process, not a network connection.

**Q: Why no username or password?**
A: Nothing outside the app can reach the file. Android gives each app its own Linux user and a private folder. Authentication is needed when a DB is reachable over a network.

**Q: Why not connect the phone straight to MySQL or PostgreSQL?**
A: The password would have to be inside the APK, where anyone can extract it. The DB would also have to be exposed to the internet. The correct way is an API back end (three-tier). TradeTrack uses that pattern for its AI feature (app → Worker → Groq).

**Q: How do you prevent SQL injection?**
A: Every query uses `?` placeholders with a separate parameter array, so user text is never interpreted as SQL.

**Q: What happens if the app crashes in the middle of saving?**
A: Multi-step writes (migrations, start session + check-in, demo reset) run in transactions. SQLite is ACID, so it either commits everything or rolls back.

**Q: How do you update the database structure for users who already have data?**
A: Versioned migrations with `PRAGMA user_version` (0 → 3), inside a transaction. They check existing columns before `ALTER TABLE`, never delete user rows, and refuse a database from a newer version.

**Q: How do many screens use the database at the same time?**
A: There is one shared connection and a promise-based operation queue, so operations run in order. Screens never call SQL directly. They read from `JournalProvider` (React Context) and call data-access functions to write.

**Q: Is it relational? Show me a relationship.**
A: Yes. `trades.session_id` is a FOREIGN KEY to `sessions.id` (one session has many trades). `session_check_ins` and `coach_session_state` also reference `sessions`. Foreign keys are enforced with `PRAGMA foreign_keys = ON`.

**Q: Which "business rule" lives in the database itself?**
A: "Only one active session" is a partial UNIQUE index on `sessions(status) WHERE status='active'`. Even if two taps arrive at the same moment, the database rejects the second one.

**Q: What does the backend database do?**
A: Cloudflare Durable Object storage (SQLite-backed key/value) caches validated market history and AI proposals and enforces the global quota of 20 AI calls per day. It never receives personal trades.

---

## Glossary

* **SQLite**: a small, serverless, file-based SQL database engine, the most widely deployed database in the world.
* **expo-sqlite**: the Expo library that gives React Native and Web apps a JavaScript API to SQLite.
* **JSI / JNI**: bridges between JavaScript and native code (JSI), and between Kotlin/Java and C/C++ (JNI).
* **WebAssembly (WASM)**: a binary format that lets C code (like SQLite) run in the browser.
* **OPFS**: Origin Private File System, private file storage for one website inside the browser.
* **COOP / COEP**: HTTP headers that make a page "cross-origin isolated", required for SharedArrayBuffer.
* **PRAGMA**: SQLite-specific commands to read or change database settings (`foreign_keys`, `user_version`, `table_info`).
* **UPSERT**: `INSERT … ON CONFLICT DO UPDATE`, which inserts or updates in one statement.
* **Durable Object**: a Cloudflare Workers feature: a single, globally unique object with its own persistent storage.
* **Migration**: a versioned change to a database schema that keeps existing data.
* **ACID**: Atomicity, Consistency, Isolation, Durability, the guarantees of a transaction.
