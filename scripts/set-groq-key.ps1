# Saves the Groq API key for the TradeTrack API, safely:
#  - you paste the key into a hidden prompt (it is never shown, never in chat, never in git),
#  - the key is checked with Groq first (GET /openai/v1/models),
#  - then it is stored with .NET user-secrets, OUTSIDE the repository:
#      %APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json   (key name: Analysis:GroqApiKey)
#  - a running API picks it up automatically (IOptionsMonitor); no restart needed.
#
# Usage:  double-click SET-GROQ-KEY.cmd   (or: .\scripts\set-groq-key.ps1)
#         .\scripts\set-groq-key.ps1 -Gold   -> saves the optional Gold-API key instead (gold history chart)
#         .\scripts\set-groq-key.ps1 -Remove -> deletes the saved Groq key
param(
    [switch]$Gold,
    [switch]$Remove,
    [SecureString]$Key   # optional, for automation; normally you are asked for it
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'server\TradeTrack.Api'
$name = if ($Gold) { 'Analysis:GoldApiKey' } else { 'Analysis:GroqApiKey' }
. (Join-Path $PSScriptRoot 'user-secrets.ps1')

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }

if ($Remove) {
    Remove-UserSecret $name
    Say "Removed $name." Green
    exit 0
}

if (-not $Key) {
    if ($Gold) {
        Say 'Paste your Gold-API key (from https://gold-api.com). Typing is hidden.' Cyan
        $Key = Read-Host 'Gold-API key' -AsSecureString
    } else {
        Say 'Paste your Groq API key (create it at https://console.groq.com/keys). Typing is hidden.' Cyan
        Say 'Tip: right-click or Ctrl+V pastes. Nothing appears on screen; that is normal.' DarkGray
        $Key = Read-Host 'Groq API key' -AsSecureString
    }
}
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Key)
try { $plain = ([Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)).Trim() }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
if (-not $plain) { Say 'No key entered. Nothing changed.' Yellow; exit 1 }

if (-not $Gold) {
    if (-not $plain.StartsWith('gsk_')) {
        Say 'Warning: Groq keys normally start with gsk_. A key from x.ai ("Grok") will NOT work; this project uses Groq (console.groq.com).' Yellow
    }
    $model = (Get-Content (Join-Path $project 'appsettings.json') -Raw | ConvertFrom-Json).Analysis.Providers.Groq.Model
    Say "Checking the key with Groq (model $model)..."
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    try {
        $models = Invoke-RestMethod -Uri 'https://api.groq.com/openai/v1/models' -Headers @{ Authorization = "Bearer $plain" } -TimeoutSec 20
        if (@($models.data.id) -contains $model) { Say "OK: Groq accepted the key, and $model is available." Green }
        else { Say "Warning: the key works, but $model is not in your model list. Change Analysis:Providers:Groq:Model in server\TradeTrack.Api\appsettings.json." Yellow }
    } catch {
        $status = $null
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        if ($status -eq 401 -or $status -eq 403) {
            Say "Groq rejected this key (HTTP $status). Nothing was saved. Copy the whole key again, or create a new one at https://console.groq.com/keys" Red
            exit 1
        }
        Say "Could not reach Groq to check the key ($($_.Exception.Message)). Saving it anyway." Yellow
    }
} else {
    # Same request the server makes (GoldHistoryService): last 7 completed days of XAU daily averages.
    Say 'Checking the key with Gold-API...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $end = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() - 86400
    $start = $end - 7 * 86400
    try {
        $rows = Invoke-RestMethod -Uri "https://api.gold-api.com/history?symbol=XAU&startTimestamp=$start&endTimestamp=$end&groupBy=day&aggregation=avg&orderBy=asc" -Headers @{ 'x-api-key' = $plain } -TimeoutSec 20
        Say "OK: Gold-API accepted the key ($(@($rows).Count) daily averages returned)." Green
    } catch {
        $status = $null
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        if ($status -eq 401 -or $status -eq 403) {
            Say "Gold-API rejected this key (HTTP $status). Nothing was saved. Copy it again from your gold-api.com dashboard." Red
            exit 1
        }
        Say "Could not reach Gold-API to check the key ($($_.Exception.Message)). Saving it anyway." Yellow
    }
}

# Merged into the user-secrets file (the JWT signing key stays). Same result as: dotnet user-secrets set <name> <value>
Set-UserSecret $name $plain
$plain = $null
Say "Saved $name in .NET user-secrets (on this laptop only, never in git):" Green
Say "  $(Get-SecretsFile)" DarkGray

# If the API is already running, it reloads the key by itself. Show what it sees now.
Start-Sleep -Seconds 2
try {
    $health = Invoke-RestMethod -Uri 'http://localhost:5080/health' -TimeoutSec 5
    $state = if ($Gold) { $health.goldHistoryKey } else { $health.aiKey }
    Say "The running API reports: $name is $state." Green
} catch {
    Say 'The API is not running right now. Start everything with START-DEMO.cmd.' DarkGray
}
