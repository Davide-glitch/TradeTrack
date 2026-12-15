# TradeTrack

A trading journal for your phone. Log every trade with the setup, the session and how you felt, then see what
actually works for you: profit and loss, win rate, your best sessions and strategies, and plain-language feedback
on your habits.

Built with Expo (SDK 58), React Native and expo-router. Your trades are stored on the device in SQLite, so the app
works offline and nothing leaves your phone.

## Screens

| Tab | What it shows |
|---|---|
| **Dashboard** | total P&L, wins and losses, filtered by all time, the last month or the last week |
| **Sessions** | the Sydney, Tokyo, London and New York market sessions and when they overlap |
| **Journal** | add and delete trades: instrument, buy or sell, entry and exit, size, P&L, session, strategy, emotion, duration and notes |
| **Analytics** | your results broken down by instrument and by emotion |
| **AI Coach** | insights computed on the device from your own trades (no cloud service, no account) |

The first start fills the journal with demo trades, so every screen has something to show; the Dashboard can restore
them at any time.

```mermaid
flowchart LR
    J[Journal: add or delete a trade] --> DB[(SQLite on the device<br/>tradetrack.db)]
    DB --> D[Dashboard]
    DB --> A[Analytics]
    DB --> C[AI Coach insights]
    S[Sessions: market hours] --> J
```

## Run it

You need Node.js and, for a phone, the Expo Go app (or an Android or iOS simulator).

```bash
npm install
npx expo start
```

Then scan the QR code with Expo Go, or press `a` (Android), `i` (iOS) or `w` (web) in the terminal.
`npm run android`, `npm run ios` and `npm run web` start a platform directly.

## Project layout

```text
app/(tabs)/        the five tabs: index (Dashboard), sessions, journal, analytics, coach
app/_layout.tsx    navigation
db/database.ts     SQLite schema, demo trades and queries
components/        shared UI pieces
constants/         colours
```
