# Lets phones on the same Wi-Fi reach TradeTrack on this laptop (phone mode):
#   TCP 5080 = TradeTrack API, TCP 8081 = Expo dev server (sends the app to Expo Go).
# Only devices on the same local network are allowed (RemoteAddress LocalSubnet), on Private and Public networks.
# Needs administrator rights: Windows asks for approval.
#
# Usage:  double-click PHONE-FIREWALL.cmd            -> add the two rules
#         PHONE-FIREWALL.cmd -Remove                 -> remove them again
param([switch]$Remove)

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    if ($Remove) { $argList += '-Remove' }
    try { Start-Process powershell -Verb RunAs -ArgumentList $argList -Wait -ErrorAction Stop }
    catch { Write-Host 'Administrator approval was declined. Nothing changed.' -ForegroundColor Yellow }
    exit
}

$rules = @(
    @{ Name = 'TradeTrack phone mode - API (TCP 5080)'; Port = 5080 },
    @{ Name = 'TradeTrack phone mode - app (TCP 8081)'; Port = 8081 }
)
foreach ($rule in $rules) {
    Get-NetFirewallRule -DisplayName $rule.Name -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    if ($Remove) {
        Write-Host "Removed: $($rule.Name)" -ForegroundColor Green
    } else {
        New-NetFirewallRule -DisplayName $rule.Name -Direction Inbound -Action Allow -Protocol TCP -LocalPort $rule.Port `
            -RemoteAddress LocalSubnet -Profile Private, Public | Out-Null
        Write-Host "Added: $($rule.Name) (devices on the same local network only)" -ForegroundColor Green
    }
}

# Clicking "Cancel" on an earlier Windows firewall prompt creates BLOCK rules for that program, and block rules win.
# (One bulk query of program filters, then only their rules: much faster than checking every rule.)
$blocks = Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue |
    Where-Object { $_.Program -match '(TradeTrack\.Api|dotnet|node)\.exe$' } |
    Get-NetFirewallRule -ErrorAction SilentlyContinue |
    Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Block' -and $_.Enabled -eq 'True' }
if ($blocks -and -not $Remove) {
    Write-Host ''
    Write-Host 'Warning: these BLOCK rules will still stop phone mode:' -ForegroundColor Yellow
    $blocks | ForEach-Object { Write-Host "  - $($_.DisplayName)" -ForegroundColor Yellow }
    Write-Host 'Delete them in "Windows Defender Firewall with Advanced Security" > Inbound Rules.' -ForegroundColor Yellow
}
Write-Host ''
Read-Host 'Done. Press Enter to close'
