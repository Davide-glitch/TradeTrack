# Helpers for .NET user-secrets: the same secrets.json file that "dotnet user-secrets" uses,
#   %APPDATA%\Microsoft\UserSecrets\<UserSecretsId from TradeTrack.Api.csproj>\secrets.json
# Written directly, so secret values never appear on a command line and no console encoding can corrupt them.
# Used by set-groq-key.ps1 and start-demo.ps1 (dot-sourced).
$script:ProjectDir = Join-Path (Split-Path $PSScriptRoot -Parent) 'server\TradeTrack.Api'

function Get-SecretsFile {
    $csproj = Join-Path $script:ProjectDir 'TradeTrack.Api.csproj'
    $id = ([xml](Get-Content $csproj -Raw)).Project.PropertyGroup.UserSecretsId | Where-Object { $_ } | Select-Object -First 1
    if (-not $id) { throw "UserSecretsId is missing in $csproj" }
    Join-Path $env:APPDATA "Microsoft\UserSecrets\$id\secrets.json"
}

function Read-Secrets {
    $file = Get-SecretsFile
    $table = [ordered]@{}
    if (Test-Path $file) {
        $json = Get-Content $file -Raw -Encoding UTF8
        if ($json -and $json.Trim()) {
            (ConvertFrom-Json $json).PSObject.Properties | ForEach-Object { $table[$_.Name] = $_.Value }
        }
    }
    $table
}

function Write-Secrets($table) {
    $file = Get-SecretsFile
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    $json = if ($table.Count) { [pscustomobject]$table | ConvertTo-Json -Depth 10 } else { '{}' }
    [IO.File]::WriteAllText($file, $json, (New-Object System.Text.UTF8Encoding $false))
}

function Get-SecretNames { @((Read-Secrets).Keys) }

function Set-UserSecret($Name, $Value) {
    $table = Read-Secrets
    $table[$Name] = $Value
    Write-Secrets $table
}

function Remove-UserSecret($Name) {
    $table = Read-Secrets
    if ($table.Contains($Name)) { $table.Remove($Name) }
    Write-Secrets $table
}
