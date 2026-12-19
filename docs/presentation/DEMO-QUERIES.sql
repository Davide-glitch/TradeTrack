-- TradeTrack: queries that show the real database (SQL Server, database TradeTrackDb).
-- In SSMS: connect to server "." with Windows Authentication, open this file, press F5.
USE TradeTrackDb;

-- 1. Our 8 tables (EF Core also keeps its own __EFMigrationsHistory table)
SELECT name AS [table] FROM sys.tables WHERE name <> '__EFMigrationsHistory' ORDER BY name;

-- 2. Foreign keys: how the tables are connected
SELECT fk.name AS foreign_key, OBJECT_NAME(fk.parent_object_id) AS from_table, OBJECT_NAME(fk.referenced_object_id) AS to_table
FROM sys.foreign_keys AS fk ORDER BY from_table;

-- 3. CHECK constraints: rules the database enforces by itself
SELECT OBJECT_NAME(parent_object_id) AS [table], name AS [constraint], definition
FROM sys.check_constraints ORDER BY [table];

-- 4. Only one active session per user (filtered unique index)
SELECT name AS [index], filter_definition FROM sys.indexes WHERE name = 'UX_TradingSessions_OneActivePerUser';

-- 5. The newest trades saved from the app
SELECT TOP 5 Id, UserId, Instrument, Direction, Pnl, Emotion, TradeDate FROM Trades ORDER BY Id DESC;

-- 6. Passwords are stored only as salted hashes
SELECT TOP 3 Id, Email, LEFT(PasswordHash, 25) + '...' AS PasswordHash FROM Users ORDER BY Id DESC;

-- 7. The AI: answers cached per market, and calls counted per user per day
SELECT Source, Pair, ExpiresAt FROM AnalysisCache;
SELECT UserId, Day, Calls FROM AiUsage ORDER BY Day DESC;
