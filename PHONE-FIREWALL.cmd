@echo off
rem Once per laptop: lets phones on the same local network reach ports 5080 (API) and 8081 (app). Windows asks for approval.
rem Remove the rules again with: PHONE-FIREWALL.cmd -Remove
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\phone-firewall.ps1" %*
