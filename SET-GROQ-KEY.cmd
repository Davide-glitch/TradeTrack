@echo off
rem Saves your Groq API key in .NET user-secrets (hidden prompt; never in git, never in chat).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\set-groq-key.ps1" %*
pause
