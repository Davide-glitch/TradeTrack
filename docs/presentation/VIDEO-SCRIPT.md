# TradeTrack: video script (about 7 minutes, two speakers)

- **Speaker A:** the idea and the features (about 3.5 minutes).
- **Speaker B:** architecture, backend, database, AI and scalability (about 3.5 minutes).
- **Who clicks:** B shares the screen of the laptop that runs TradeTrack and clicks for both parts. A talks during Part 1.
- **Wording:** say the lines naturally; you don't have to read them word for word. Replace [A] and [B] with your names.

**What we present (both of us say the same):**

| Part | Technology |
|---|---|
| App | React Native + Expo + TypeScript (Android, iPhone, web) |
| Backend | Our own C# ASP.NET Core Web API |
| Database | Microsoft SQL Server, used through Entity Framework Core |
| AI | Groq (model gpt-oss-20b), called only by our server |
| Prices | Public market APIs: Binance, Kraken, Frankfurter, Gold-API |

---

## Before you record (about 15 minutes)

1. Double-click `START-DEMO.cmd` and wait for "Ready".
2. **Make a fresh account for the video.** In the app, click "Create account". Use a made-up email such as `alex@tradetrack.local` and a password you remember. Every new account gets 30 demo trades. Then click "Log out", so the video starts on the login screen.
3. **Open the tabs, all in one browser window:**
   - the app: http://localhost:8081
   - Swagger: http://localhost:5080/swagger
   - the A3 diagram: drag `docs/presentation/images/tradetrack-a3-final.png` into a new tab
4. **Prepare SQL Server Management Studio.** Connect to server `.`, open a New Query on `TradeTrackDb`, and paste these two queries. Don't run them yet.
   ```sql
   SELECT TOP 5 Id, UserId, Instrument, Direction, Pnl, Emotion, TradeDate FROM Trades ORDER BY Id DESC;
   SELECT TOP 3 Id, Email, LEFT(PasswordHash, 25) AS PasswordHash FROM Users ORDER BY Id DESC;
   ```
5. **Keep the screen clean.** Turn on Do Not Disturb and close other apps. Keep the browser window in front: the app pauses prices and the AI while its window is hidden.
6. **Mind the AI limit.** Each account gets 5 AI analyses per day. Repeating the same market within 15 minutes is free (cached), so don't click "Analyze Market" too often while you rehearse.
7. **Start the recording.** Start the call (Zoom, Teams or Discord). B shares the screen and records, with the call's Record button or with OBS Studio (free). Record in 1080p, not 4K.

Do one rehearsal before the real take.

---

## Part 1, Speaker A: the idea and the features (0:00 to 3:25)

### 0:00 Intro (20 s)
**Show:** the login screen.

**A:** "Hi, we are [A] and [B], and this is TradeTrack: a trading journal with an anti-tilt coach and an AI market agent. Tilt is when a trader gets emotional, for example after a loss, and starts making bad decisions. TradeTrack helps traders record their trades and notice tilt early."

### 0:20 Login (15 s)
**Show:** B types the email and password, then clicks "Log in".

**A:** "Every trader has a personal account. After logging in, the journal is private: each user sees only their own data."

### 0:35 Dashboard (35 s)
**Show:** click "Demo examples". Click "7 Days", "30 Days", then "All Time". Scroll down to the chart of the last 10 trades.

**A:** "This is the Dashboard, an overview of the trader's performance: net profit or loss, the win rate, wins and losses, the average result per trade, and breakeven trades. Users can filter by the last 7 days, the last 30 days or all time. Every new account gets 30 demo trades, so you can explore the app right away. The chart shows the last 10 trades: green is profit, red is loss."

### 1:10 Analytics (30 s)
**Show:** the Analytics tab, still on "Demo examples". Scroll to Core Statistical Metrics, then Trading Psychology Analysis, then Performance by Instrument.

**A:** "Analytics goes deeper. Profit factor compares the money won with the money lost, and we compare the average win with the average loss. The psychology analysis shows the win rate for each emotion. So a trader can see, for example, that they lose more often when they trade nervous or frustrated."

### 1:40 Start a session with a check-in (35 s)
**Show:**
1. Click "My trades", then open the Sessions tab and click "Start Session".
2. Choose "Nervous" and stress 4, then click "Start Session".
3. The card "A moment to check in" appears.

**A:** "Now a real session. A trader starts a session when they begin trading and ends it when they finish. First, the app asks how they feel: their mood, and their stress from 1 to 5. Let's say nervous, stress 4. The coach reacts right away: it noticed the high stress and suggests a five-minute break. It's a reminder, not a lock: the trader stays in control."

### 2:15 Log a trade (35 s)
**Show:**
1. Click "Log a trade".
2. Fill in:
   - Instrument: EUR/USD
   - Direction: BUY
   - Entry price: 1.0850
   - Exit price: 1.0870
   - Position size: 1
   - Profit / Loss: 200
   - Strategy: Breakout
   - Emotional state: Nervous
   - Notes: "Demo trade"
3. Leave the date empty and click "Save Trade".

**A:** "During the session, the trader logs each trade: the market, buy or sell, the entry and exit price, the position size, the result, the strategy, the emotion they felt, and notes. The time is filled in automatically, and the trade is saved in this session."

### 2:50 Journal and Coach (35 s)
**Show:**
1. The Journal tab: the new trade is on top. Point at the search box.
2. The Coach tab: "Session check-ins", "Your weekly habits", then "Adjust coaching thresholds".

**A:** "The Journal lists all trades, with search, edit and delete. And this is the Coach. It shows the check-ins before and after each session, and the trader's weekly habits. Its rules look for overtrading, which by default is 5 trades in 30 minutes, 3 losses in a row, sessions longer than 2 hours, and high stress. Each trader can change these limits. [B], over to you: how does it all work inside?"

---

## Part 2, Speaker B: architecture, backend, database, AI, scalability (3:25 to 7:00)

### 3:25 Architecture (40 s)
**Show:** the A3 diagram tab.

**B:** "TradeTrack has a three-tier architecture, and we don't use any Backend-as-a-Service: we wrote our own backend. First, the client: a React Native app built with Expo and TypeScript, which runs on Android, iPhone and the web. Second, our backend: a C# ASP.NET Core Web API. Third, the database: Microsoft SQL Server. The app never talks to the database directly; it only calls our API, with HTTP and JSON. Live prices come from public APIs like Binance and Kraken, and the AI model, Groq, is called only by our server."

### 4:05 From the app to the database (50 s)
**Show:**
1. The Swagger tab: scroll through the endpoints.
2. SSMS: run the first query. The trade A just saved is on top.
3. Run the second query: the password hashes.

**B:** "This is our API in Swagger: login, trades, sessions, check-ins, coach and AI. When [A] saved that trade, the app sent a POST request with the user's login token, a JWT. The server checked the token, validated the trade, and Entity Framework Core turned it into a parameterized SQL INSERT, so SQL injection isn't possible. And here it is in SQL Server: the trade we just saved. The database has 8 tables, with foreign keys, CHECK constraints, and a rule that allows only one active session per user. Passwords are stored only as hashes."

### 4:55 The AI agent (45 s)
**Show:**
1. In the app, go to the Dashboard and click "Open AI Trading Agent".
2. Choose Crypto, then Kraken.
3. In "Online AI analysis · BTC/USD", tick "I am 18 or older" and click "Analyze Market".
4. Scroll through the answer.

**B:** "Now the AI agent. When I click Analyze, the app asks our server, never the AI directly. The server downloads the last 200 hourly prices, calculates indicators like RSI, moving averages and MACD, and sends them to the Groq model with a strict JSON format, so it can only answer BUY, SELL or WAIT. Then the server replaces the explanation with facts it checked itself, so the AI can't invent numbers. The answer is cached in SQL Server for 15 minutes, each user has a daily limit, and the API key never leaves the server. And it's not financial advice: the app can't place trades."

### 5:40 Scalability (65 s)
**Show:** the A3 diagram, zoomed on the scalability table at the bottom.

**B:** "How would it scale? Today, for about 10 users, everything runs on one laptop. At 10,000 users, that one machine breaks first, and our in-memory cache only works inside one server. So we would move to the cloud, with several copies of the API behind a load balancer. That's easy, because the API is stateless: the login lives in the JWT, not in server memory. The cache would move to Redis, and the database to a managed SQL Server with backups. At 1,000,000 users, the database is the hardest part: we would add read replicas and split the Trades table by user. The AI would run in the background every 15 minutes for each market, and users would only read the cache, so the AI cost depends on the number of markets, not on the number of users. And instead of every phone asking for prices every 30 seconds, the server would push them with WebSockets."

### 6:45 Closing (15 s)
**B:** "So: our own C# backend, a real SQL Server database, and an AI that our server double-checks."

**A:** "Thank you for watching!"

*Optional, only if you have 10 seconds left.* **B:** "We also connected an AI coding agent to our code, with a guide file called CLAUDE.md. Anyone can ask it how the app works, and it answers with the exact files."

---

## After recording
- Watch it once: about 7 minutes, both voices clear, the screen readable.
- 1080p is fine. Only compress it if it's 4K, and not too much.
- Upload it to the form by **Sunday 20 December**: one submitter email, both names, and the video.

## If something goes wrong while recording
| Problem | Fix |
|---|---|
| "Cannot reach the server" | The API window was closed. Run `START-DEMO.cmd` again. |
| Prices frozen, or "Analyze Market" does nothing | The browser window was hidden. Bring it to the front, and tick "I am 18 or older" again. |
| The AI says the daily limit is used | Log in with another account, or show the cached answer (it's still a real answer). |
| Anything else | See `DEMO-CHECKLIST.md`. |
