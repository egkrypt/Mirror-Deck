[CmdletBinding(SupportsShouldProcess, ConfirmImpact='High')]
param([string] $EngineExe = (Join-Path $PSScriptRoot 'MirrorDeck.App.exe'), [switch] $Remove)
$ErrorActionPreference = 'Stop'
$path = [IO.Path]::GetFullPath($EngineExe)
if ((Split-Path -Leaf $path) -notin 'MirrorDeck.Engine.exe','MirrorDeck.App.exe') { throw 'Unexpected engine name.' }
if (!$Remove -and !(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'Engine not found.' }
$sha = [Security.Cryptography.SHA256]::Create()
$hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($path.ToUpperInvariant()))).Replace('-','').Substring(0,16)
$sha.Dispose()
foreach ($protocol in 'TCP','UDP') {
    $id = "MirrorDeck-$hash-$protocol"
    $ports = if ($protocol -eq 'TCP') {7000,7100} else {5353,6000,6001,7011}
    $rule = Get-NetFirewallRule -Name $id -ErrorAction SilentlyContinue
    if ($Remove) {
        if ($rule -and $PSCmdlet.ShouldProcess($id,'Remove this rule')) { Remove-NetFirewallRule -Name $id }
    } elseif (!$rule -and $PSCmdlet.ShouldProcess($path, "Allow Private LocalSubnet $protocol $ports")) {
        New-NetFirewallRule -Name $id -DisplayName $id -Program $path -Protocol $protocol -LocalPort $ports -Direction Inbound -Action Allow -RemoteAddress LocalSubnet -Profile Private
    }
}
