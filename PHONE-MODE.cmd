@echo off
rem Starts TradeTrack so phones on the same Wi-Fi can use it through the Expo Go app (API, web app and QR code).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start-demo.ps1" -Phone %*
pause
