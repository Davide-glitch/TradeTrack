-- TradeTrack database (Microsoft SQL Server, database TradeTrackDb)
USE TradeTrackDb;

-- 1. Users: passwords are stored only as hashes
SELECT Id, Email, DisplayName, LEFT(PasswordHash, 20) + '...' AS PasswordHash, CreatedAt
FROM Users;

-- 2. Trading sessions
SELECT Id, UserId, StartTime, EndTime, Status
FROM TradingSessions;

-- 3. Mood check-ins before and after each session
SELECT SessionId, Phase, Mood, Stress, Notes
FROM SessionCheckIns;

-- 4. Trades saved from the app (newest first)
SELECT Id, UserId, SessionId, Instrument, Direction, EntryPrice, ExitPrice, Pnl, Strategy, Emotion, Notes
FROM Trades
WHERE IsDemo = 0
ORDER BY Id DESC;

-- 5. Results per user
SELECT u.DisplayName,
       COUNT(*) AS Trades,
       SUM(CASE WHEN t.Pnl > 0 THEN 1 ELSE 0 END) AS Wins,
       SUM(CASE WHEN t.Pnl < 0 THEN 1 ELSE 0 END) AS Losses,
       SUM(t.Pnl) AS NetProfit
FROM Trades AS t
JOIN Users AS u ON u.Id = t.UserId
WHERE t.IsDemo = 0
GROUP BY u.DisplayName;

-- 6. Coach thresholds per user
SELECT UserId, FrequentTrades, WindowMinutes, ConsecutiveLosses, LongSessionMinutes
FROM CoachPreferences;

-- 7. AI answers cached per market
SELECT Source, Pair, ExpiresAt
FROM AnalysisCache;

-- 8. AI calls per user per day
SELECT UserId, Day, Calls
FROM AiUsage;

-- 9. How the tables are connected (foreign keys)
SELECT OBJECT_NAME(parent_object_id) AS FromTable, OBJECT_NAME(referenced_object_id) AS ToTable
FROM sys.foreign_keys
ORDER BY FromTable;
