# TradeTrack API (ASP.NET Core + SQL Server)

C# ASP.NET Core 10 Web API for the TradeTrack app. Stores everything in Microsoft SQL Server through Entity Framework Core. Full architecture: `../docs/presentation/ARCHITECTURE.md`.

## Requirements
- .NET 10 SDK
- SQL Server (Developer/Express) on this computer, Windows authentication. Connection string in `TradeTrack.Api/appsettings.Development.json`.

## Run
Easiest: double-click `START-DEMO.cmd` in the repository root (starts this API and the web app). Or manually:
```powershell
cd TradeTrack.Api
dotnet run --launch-profile http
```
- API: http://localhost:5080 · Swagger UI: http://localhost:5080/swagger · Health: http://localhost:5080/health (database status, and whether the AI key is set)
- Phones on the same Wi-Fi: `dotnet run --launch-profile lan` listens on all network interfaces (`http://*:5080`). `PHONE-MODE.cmd` in the repository root does this, and `PHONE-FIREWALL.cmd` opens the firewall for the local subnet.
- The database `TradeTrackDb` is created and migrated automatically at startup. Open it in SSMS with server name `.`.

## Secrets (never commit)
Stored with .NET user-secrets in `%APPDATA%\Microsoft\UserSecrets\3b548e8c-8f27-4f98-a994-b72d3f4f10f2\secrets.json`, outside the repository.
- **Groq key (AI):** double-click `SET-GROQ-KEY.cmd` in the repository root. It asks for the key in a hidden prompt, checks it with Groq, and saves it as `Analysis:GroqApiKey`. A running API picks it up without a restart (`IOptionsMonitor`), and `GET /health` then shows `"aiKey": "set"`.
- **JWT signing key:** `START-DEMO.cmd` creates a random one on the first run on a laptop.
- **Gold-API key (optional, for the gold history chart):** double-click `SET-GOLD-KEY.cmd` in the repository root (checked with Gold-API, then saved as `Analysis:GoldApiKey`).

Manual equivalent (the value is visible in the terminal):
```powershell
cd TradeTrack.Api
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>"
dotnet user-secrets set "Analysis:GroqApiKey" "<free key from console.groq.com>"
dotnet user-secrets set "Analysis:GoldApiKey" "<optional gold-api.com key>"
```
In production, use environment variables instead, e.g. `Jwt__SigningKey`, `Analysis__GroqApiKey`, `ConnectionStrings__TradeTrack`.

## AI provider (`appsettings.json` → `Analysis`)
`Provider` chooses the AI: `Groq` (cloud, needs the key) or `Local` (Ollama on this computer, model `qwen3:8b`, no key). Both are listed under `Providers`; the code is the same because both use the OpenAI-compatible chat API.

## AI limits (`appsettings.json` → `Analysis`)
5 model calls per user per UTC day, 60 s between a user's calls, and 20 calls per UTC day for all users together. A cached answer for the same market (15 min for hourly data) costs nothing.

## Tests
```powershell
dotnet test   # 28 tests; uses a separate database TradeTrackDb_Tests (dropped and recreated each run)
```

## Migrations
```powershell
dotnet tool restore
dotnet ef migrations add <Name> --project TradeTrack.Api --output-dir Data/Migrations
dotnet ef database update --project TradeTrack.Api
```
