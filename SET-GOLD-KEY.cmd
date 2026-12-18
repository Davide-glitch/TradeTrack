@echo off
rem Optional: saves a free Gold-API key (gold-api.com) for the gold history chart. Hidden prompt; never in git.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\set-groq-key.ps1" -Gold %*
pause
