# Presentation-day checklist

Recording the video instead of presenting live? Follow `VIDEO-SCRIPT.md`: it has the script for both speakers and the recording steps.

## Once, before the day
- [ ] Groq key saved: `SET-GROQ-KEY.cmd` prints "OK: Groq accepted the key".
- [ ] `START-DEMO.cmd` prints OK on every line, including "AI key set".
- [ ] AI tried once: AI Trading Agent → Crypto → Kraken → BTC/USD → "I am 18 or older" → Analyze Market → a BUY / SELL / WAIT card appears.
- [ ] Optional: gold history chart enabled with `SET-GOLD-KEY.cmd` (free key from gold-api.com). Without it, the gold screen honestly says history is unavailable; spot gold still works.
- [ ] Optional phone demo: `PHONE-FIREWALL.cmd` approved once, Expo Go installed on the phone, and the app opened once through `PHONE-MODE.cmd` (the first load on a phone takes about a minute).
- [ ] The A3 sheet is redrawn with the new architecture (`A3-ARCHITECTURE.html`); the old sheet still shows Cloudflare and SQLite.

## 10 minutes before
- [ ] Laptop on the charger, sleep turned off.
- [ ] Internet is on. Prices and AI need it; a phone hotspot works if the university Wi-Fi blocks something.
- [ ] Double-click `START-DEMO.cmd` (or `PHONE-MODE.cmd` to show it on a phone too) and wait for "Ready".
- [ ] Browser tab 1: http://localhost:8081, logged in. Keep this window in front: like a phone app in the background, the app pauses prices and AI while its window is hidden or minimized.
- [ ] Browser tab 2: http://localhost:5080/swagger (proves the backend is ours).
- [ ] SSMS connected to server `.` → `TradeTrackDb` → Tables.
- [ ] Claude Code open in the `TradeTracker` folder for the teacher's questions (it reads `CLAUDE.md`).

## Live demo (about 2 minutes)
1. Dashboard: "the data comes from SQL Server, through our API, with my JWT".
2. Sessions → Start Session (mood and stress check-in) → Log a trade.
3. SSMS: `SELECT TOP 5 * FROM Trades ORDER BY Id DESC` → the new trade is there.
4. AI Trading Agent → Kraken BTC/USD → Analyze Market. Explain: the key is only on the server, there is a quota, the answer is cached per market, and the text is replaced by verified facts.
5. Swagger: show the endpoints and the "Authorize" button (JWT).

## If something goes wrong
| Problem | Fix |
|---|---|
| The app says it cannot reach the server | The API window was closed. Run `START-DEMO.cmd` again. |
| The API window shows a SQL error | SQL Server is stopped. Run `net start MSSQLSERVER` as administrator, then `START-DEMO.cmd`. |
| AI: "not configured" | Run `SET-GROQ-KEY.cmd`. No restart is needed. |
| AI: quota used up or "rate limited" | Our limit is 5 calls per user and 20 in total per UTC day (`appsettings.json` → `Analysis`), or Groq's free tier is busy. A cached answer still shows, or log in with a second account. This is a feature: it protects the free tier. |
| No internet | Journal, sessions, coach and SQL still work, because they run on the laptop. Prices and AI need internet. |
| Prices frozen or "Analyze Market" does nothing | The browser window was hidden or minimized, so the app paused (on purpose, like a phone app in the background). Bring the window to the front; tick "I am 18 or older" again. |
| Phone: Expo Go cannot connect, or the app says it cannot reach the server | Phone and laptop must be on the same Wi-Fi. Run `PHONE-FIREWALL.cmd` once. If it still fails, the Wi-Fi blocks devices from each other: connect the laptop to the phone's hotspot and run `PHONE-MODE.cmd` again. |
| The web page is blank or stuck | Close the "TradeTrack web app" window and run `START-DEMO.cmd` again. |
