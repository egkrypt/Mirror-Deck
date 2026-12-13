param(
    [string] $EngineExe,
    [switch] $Remove
)

$ErrorActionPreference = 'Stop'

$ruleNames = @(
    'MirrorDeck Engine (AirPlay TCP)',
    'MirrorDeck Engine (AirPlay UDP)'
)

foreach ($name in $ruleNames) {
    Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue | Remove-NetFirewallRule
}

if ($Remove) {
    Write-Output 'Removed MirrorDeck Windows Firewall rules.'
    exit 0
}

if (!$EngineExe) {
    $EngineExe = Join-Path $PSScriptRoot 'MirrorDeck.Engine.exe'
}
$EngineExe = (Resolve-Path -LiteralPath $EngineExe).Path

New-NetFirewallRule `
    -DisplayName 'MirrorDeck Engine (AirPlay TCP)' `
    -Description 'Allow inbound AirPlay RTSP and mirroring TCP traffic for MirrorDeck on Private networks.' `
    -Direction Inbound `
    -Action Allow `
    -Protocol TCP `
    -LocalPort 7000,7001,7100 `
    -Program $EngineExe `
    -Profile Private | Out-Null

New-NetFirewallRule `
    -DisplayName 'MirrorDeck Engine (AirPlay UDP)' `
    -Description 'Allow inbound AirPlay timing, audio, and mDNS UDP traffic for MirrorDeck on Private networks.' `
    -Direction Inbound `
    -Action Allow `
    -Protocol UDP `
    -LocalPort 5353,6000,6001,7011 `
    -Program $EngineExe `
    -Profile Private | Out-Null

Write-Output "Configured Private-profile Windows Firewall rules for $EngineExe."
