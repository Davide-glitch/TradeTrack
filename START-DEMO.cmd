@echo off
rem Starts SQL Server check, the TradeTrack API (port 5080) and the web app (port 8081).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start-demo.ps1" %*
pause
