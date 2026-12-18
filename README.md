# TradeTrack

A trading journal with an anti-tilt psychology coach and an AI market agent. University project for the Mobile Systems Applications course.

**Three tiers, no BaaS:** a React Native + Expo app (Android, iOS, web), our own C# ASP.NET Core 10 Web API, and a Microsoft SQL Server database accessed through Entity Framework Core.

## Run it (Windows laptop)
Needs the .NET 10 SDK, Node.js, and SQL Server (Developer or Express) with Windows authentication.

1. Double-click **`START-DEMO.cmd`**. It starts the API (http://localhost:5080, Swagger at `/swagger`) and the web app (http://localhost:8081).
2. AI (optional): create a free key at https://console.groq.com/keys, double-click **`SET-GROQ-KEY.cmd`**, and paste the key. Typing is hidden; the key is stored in .NET user-secrets on the laptop, never in git.
3. Gold history chart (optional): create a free key at https://gold-api.com and double-click **`SET-GOLD-KEY.cmd`**.
4. Create an account in the app (every new account gets 30 demo trades). On the main demo laptop there is also a local demo account in `server/DEMO-ACCOUNT.md`, which is kept out of git.

## On a phone (Android or iPhone, same Wi-Fi as the laptop)
1. Once per laptop: double-click **`PHONE-FIREWALL.cmd`** and approve the Windows prompt. It lets devices on the same local network reach ports 5080 (API) and 8081 (app). `PHONE-FIREWALL.cmd -Remove` undoes it.
2. Double-click **`PHONE-MODE.cmd`** instead of `START-DEMO.cmd`. The API then also listens on the Wi-Fi address.
3. On the phone, install **Expo Go**, then scan the QR code in the "TradeTrack web app" window (Android: Expo Go > Scan QR code; iPhone: Camera app), or type the `exp://` address that `PHONE-MODE.cmd` prints.

The phone app finds the API by itself: it uses the address of the laptop that served it (`services/serverAddress.ts`). If the Wi-Fi blocks phone-to-laptop traffic (common on university networks), connect the laptop to the phone's hotspot and run `PHONE-MODE.cmd` again.

## Documentation
- Architecture, database, security, scalability: `docs/presentation/ARCHITECTURE.md`
- A3 drawing guide: `docs/presentation/A3-ARCHITECTURE.html`
- Presentation-day checklist: `docs/presentation/DEMO-CHECKLIST.md`
- Video script (about 7 minutes, two speakers): `docs/presentation/VIDEO-SCRIPT.md`
- Backend: `server/README.md`
- Guide for AI agents answering questions about the code: `CLAUDE.md`

## Tests
`cd server; dotnet test` (27 backend tests) · `npm test` (70 app tests) · `npm run typecheck` · `npm run lint`
