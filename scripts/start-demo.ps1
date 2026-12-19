# Starts the whole TradeTrack demo on this laptop:
#   SQL Server (Windows service) -> TradeTrack API (C# ASP.NET Core, port 5080) -> web app (Expo, port 8081)
# Old copies on ports 5080 and 8081 are stopped first, so this is also "restart everything".
#
# Usage:  double-click START-DEMO.cmd   (or: .\scripts\start-demo.ps1)
#         .\scripts\start-demo.ps1 -ApiOnly   -> only SQL Server + API
#         PHONE-MODE.cmd (= -Phone)           -> also reachable from phones on the same Wi-Fi (Expo Go app)
param([switch]$ApiOnly, [switch]$Phone)
$root = Split-Path $PSScriptRoot -Parent
$api = Join-Path $root 'server\TradeTrack.Api'

function Step($text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Ok($text) { Write-Host "   OK    $text" -ForegroundColor Green }
function Note($text) { Write-Host "   NOTE  $text" -ForegroundColor Yellow }
function Fail($text) { Write-Host "   ERROR $text" -ForegroundColor Red; exit 1 }
function Listening($port) { [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) }

Step 'Tools'
foreach ($tool in 'dotnet', 'node', 'npm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { Fail "$tool is not installed (or not on PATH)." }
}
Ok ".NET SDK $(dotnet --version) | Node $(node --version)"

Step 'SQL Server'
$sql = Get-Service -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'MSSQLSERVER' -or $_.Name -like 'MSSQL$*' } | Select-Object -First 1
if (-not $sql) { Fail 'No SQL Server service found. Install SQL Server (Developer or Express).' }
if ($sql.Status -ne 'Running') {
    try { Start-Service $sql.Name -ErrorAction Stop; Ok "started $($sql.Name)" }
    catch { Fail "SQL Server ($($sql.Name)) is stopped. Start it as administrator: net start $($sql.Name)" }
} else { Ok "service $($sql.Name) is running" }
if ($sql.Name -ne 'MSSQLSERVER') {
    Note "Named instance: set Server=.\$($sql.Name.Substring(6)) in server\TradeTrack.Api\appsettings.Development.json"
}

Step 'Secrets (.NET user-secrets on this laptop, never in git)'
. (Join-Path $PSScriptRoot 'user-secrets.ps1')
$names = Get-SecretNames
if ($names -notcontains 'Jwt:SigningKey') {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    Set-UserSecret 'Jwt:SigningKey' ([Convert]::ToBase64String($bytes))
    Ok 'created a random JWT signing key (first run on this laptop)'
} else { Ok 'JWT signing key is set' }
if ($names -contains 'Analysis:GroqApiKey') { Ok 'Groq AI key is set' }
else { Note 'Groq AI key is missing: the AI panel will say "not configured". Run SET-GROQ-KEY.cmd (no restart needed).' }

$ip = $null
if ($Phone) {
    Step 'Phone mode: Wi-Fi address and firewall'
    # The interface Windows uses for the internet (lowest route + interface metric) is the one phones can reach.
    $route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Sort-Object { $_.RouteMetric + (Get-NetIPInterface -InterfaceIndex $_.InterfaceIndex -AddressFamily IPv4).InterfaceMetric } |
        Select-Object -First 1
    if (-not $route) { Fail 'The laptop is not connected to a network. Connect to Wi-Fi (or to your phone hotspot) and try again.' }
    $ip = (Get-NetIPAddress -InterfaceIndex $route.InterfaceIndex -AddressFamily IPv4 | Select-Object -First 1).IPAddress
    $category = (Get-NetConnectionProfile -InterfaceIndex $route.InterfaceIndex -ErrorAction SilentlyContinue).NetworkCategory
    Ok "laptop address: $ip ($($route.InterfaceAlias), $category network)"
    # Phones get through if our port rules exist (PHONE-FIREWALL.cmd) or if Windows already allows both programs on this
    # kind of network (the "Allow access" popup). A BLOCK rule for either program (popup "Cancel") wins over any allow rule.
    $kind = if ("$category" -eq 'DomainAuthenticated') { 'Domain' } else { "$category" }
    $appRules = Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue | Where-Object { $_.Program -match '(TradeTrack\.Api|node)\.exe$' } | ForEach-Object {
        $program = $_.Program
        $_ | Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object { $_.Direction -eq 'Inbound' -and $_.Enabled -eq 'True' -and ("$($_.Profile)" -match "Any|$kind") } |
            ForEach-Object { [pscustomobject]@{ Program = $program; Action = "$($_.Action)"; Name = $_.DisplayName } }
    }
    $blocked = @($appRules | Where-Object { $_.Action -eq 'Block' })
    $apiAllowed = $appRules | Where-Object { $_.Action -eq 'Allow' -and $_.Program -match 'TradeTrack\.Api' }
    $nodeAllowed = $appRules | Where-Object { $_.Action -eq 'Allow' -and $_.Program -match 'node\.exe' }
    if ($blocked.Count) { Note "firewall BLOCK rules stop phones: $(($blocked.Name | Select-Object -Unique) -join ', '). Delete them in 'Windows Defender Firewall with Advanced Security' > Inbound Rules." }
    elseif ((Get-NetFirewallRule -DisplayName 'TradeTrack phone mode*' -ErrorAction SilentlyContinue) -or ($apiAllowed -and $nodeAllowed)) { Ok "firewall lets phones on this $category network reach the API and the app" }
    else { Note 'firewall: phones may be blocked. Run PHONE-FIREWALL.cmd once (Windows asks for approval), or click "Allow access" if Windows asks about TradeTrack.Api or Node.js.' }
}

Step 'Stopping old servers on ports 5080 and 8081'
$stopped = $false
foreach ($port in 5080, 8081) {
    $owners = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique
    foreach ($id in $owners) {
        if ($id -le 4) { continue }
        $name = (Get-Process -Id $id -ErrorAction SilentlyContinue).ProcessName
        taskkill /PID $id /T /F | Out-Null   # /T also stops child processes (Metro workers)
        Ok "stopped $name (pid $id) on port $port"
        $stopped = $true
    }
}
if ($stopped) { Start-Sleep -Seconds 2 } else { Ok 'nothing was running' }

Step 'Building the API (about 30 seconds)'
Push-Location -LiteralPath $api
$buildOutput = dotnet build -nologo -v q 2>&1
$built = $LASTEXITCODE -eq 0
Pop-Location
if (-not $built) { $buildOutput | Select-Object -Last 12 | ForEach-Object { Write-Host "   $_" -ForegroundColor Red }; Fail 'The API does not build. Read the errors above.' }
Ok 'built'

Step 'Starting the API (new window "TradeTrack API")'
# The built API is started directly: faster and more reliable than "dotnet run".
# Phone mode listens on all network interfaces (http://*:5080); otherwise only this computer can reach it.
$urls = if ($Phone) { 'http://*:5080' } else { 'http://localhost:5080' }
$apiCommand = "`$Host.UI.RawUI.WindowTitle = 'TradeTrack API - port 5080 - close to stop'; Set-Location -LiteralPath '$api'; `$env:ASPNETCORE_ENVIRONMENT = 'Development'; `$env:ASPNETCORE_URLS = '$urls'; dotnet bin\Debug\net10.0\TradeTrack.Api.dll"
Start-Process powershell -ArgumentList '-NoExit', '-ExecutionPolicy', 'Bypass', '-Command', $apiCommand
$health = $null
$deadline = (Get-Date).AddSeconds(150)
while (-not $health -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 2
    try { $health = Invoke-RestMethod -Uri 'http://localhost:5080/health' -TimeoutSec 5 -ErrorAction Stop }
    catch { if ($_.Exception.Response) { Fail 'The API is running but cannot reach SQL Server. Read the "TradeTrack API" window.' } }
}
if (-not $health) { Fail 'The API did not start within 150 s. Read the error in the "TradeTrack API" window.' }
Ok 'API       http://localhost:5080  (Swagger UI: http://localhost:5080/swagger)'
Ok "Database  $($health.database): SQL Server, database TradeTrackDb (SSMS server name: .)"
if ($health.aiKey -eq 'set') { Ok "AI        $($health.aiProvider): model $($health.model), key set" }
elseif ($health.aiKey -eq 'not needed') { Ok "AI        $($health.aiProvider): local model $($health.model), no key needed (Ollama must be running)" }
else { Note 'AI        key missing -> run SET-GROQ-KEY.cmd' }
if ($Phone) {
    try { Invoke-RestMethod -Uri "http://${ip}:5080/health" -TimeoutSec 5 -ErrorAction Stop | Out-Null; Ok "API also answers on the Wi-Fi address: http://${ip}:5080" }
    catch { Note "the API does not answer on http://${ip}:5080; read the TradeTrack API window." }
}

if (-not $ApiOnly) {
    Step 'Starting the web app (new window "TradeTrack web app")'
    if (-not (Test-Path (Join-Path $root 'node_modules'))) {
        Note 'first run on this laptop: installing app packages (npm install), this takes a few minutes'
        Push-Location $root; npm install; Pop-Location
    }
    # Phone mode: the QR code points phones at this laptop's Wi-Fi address (the app then uses the API at the same address).
    $phoneSetup = if ($Phone) { "`$env:REACT_NATIVE_PACKAGER_HOSTNAME = '$ip'; " } else { '' }
    $expoArgs = if ($Phone) { '--web --port 8081 --host lan' } else { '--web --port 8081' }
    $title = if ($Phone) { 'TradeTrack web app - port 8081 - QR code for phones - close to stop' } else { 'TradeTrack web app - port 8081 - close to stop' }
    $webCommand = "`$Host.UI.RawUI.WindowTitle = '$title'; Set-Location -LiteralPath '$root'; `$env:NODE_OPTIONS = '--max-old-space-size=4096'; ${phoneSetup}npx expo start $expoArgs"
    Start-Process powershell -ArgumentList '-NoExit', '-ExecutionPolicy', 'Bypass', '-Command', $webCommand
    $deadline = (Get-Date).AddSeconds(120)
    while (-not (Listening 8081) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
    if (-not (Listening 8081)) { Fail 'The web app did not start. Read the "TradeTrack web app" window.' }
    Ok 'Web app   http://localhost:8081  (Expo opens it in your browser; the first load takes about 30 s)'
}

Step 'Ready'
if ($Phone -and -not $ApiOnly) {
    Write-Host '   On the phone (same Wi-Fi as this laptop):' -ForegroundColor Cyan
    Write-Host '     1. Install "Expo Go" from Google Play or the App Store.'
    Write-Host '     2. Android: Expo Go > "Scan QR code". iPhone: the Camera app.'
    Write-Host '        Scan the QR code in the "TradeTrack web app" window,'
    Write-Host "        or type this address in Expo Go: exp://${ip}:8081"
    Write-Host "     3. Log in. The phone uses the API at http://${ip}:5080"
    Write-Host '   The first load on a phone takes about a minute (the app is bundled for Android/iOS once).'
    Write-Host '   Nothing loads? Run PHONE-FIREWALL.cmd once, or connect the laptop to your phone''s hotspot and run PHONE-MODE.cmd again.'
}
Write-Host '   Log in with the demo account in server\DEMO-ACCOUNT.md, or use "Create account".'
Write-Host '   Stop: close the "TradeTrack API" and "TradeTrack web app" windows. Restart: run START-DEMO.cmd again.'
