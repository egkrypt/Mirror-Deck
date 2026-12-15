# Historical Windows receiver helper. For 1.1 desktop previews use stage-preview.ps1.
param(
    [string] $Configuration = 'Release',
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$')]
    [string] $Version = '1.0.0',
    [string] $AppDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$appDir = if ($AppDirectory) { (Resolve-Path -LiteralPath $AppDirectory).Path } else {
    Join-Path $root "src\MirrorDeck.Receiver\bin\$Configuration\net10.0-windows10.0.19041.0\win-x64"
}
$nativeDll = Join-Path $appDir 'MirrorDeck.Native.dll'

if (!(Test-Path -LiteralPath $nativeDll)) {
    throw "MirrorDeck.Native.dll not staged at $appDir. Run scripts/build-native.ps1 first."
}

$distDir = (New-Item -ItemType Directory -Force -Path (Join-Path $root 'artifacts\dist')).FullName
$stageDir = Join-Path $distDir "MirrorDeck-$Version-win-x64"
if (Test-Path -LiteralPath $stageDir) {
    $stage = Get-Item -LiteralPath $stageDir
    if (!$stage.PSIsContainer -or ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ![string]::Equals($stage.Parent.FullName, $distDir, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unexpected staging path: $stageDir"
    }
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

Copy-Item -Path (Join-Path $appDir '*') -Destination $stageDir -Recurse -Exclude '*.pdb','MirrorDeck.PlaybackProbe.dll'
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stageDir
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination $stageDir
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stageDir
$docsDir = (New-Item -ItemType Directory -Path (Join-Path $stageDir 'docs')).FullName
foreach ($file in @('SETUP-AND-COMPATIBILITY.md', 'PHASES-1-6.md', 'RELEASE-AUDIT.md', 'PROJECT-PLAN.md')) {
    Copy-Item -LiteralPath (Join-Path $root "docs\$file") -Destination $docsDir
}
foreach ($file in @('HANDOFF.md', 'MirrorDeck-Next-Steps.txt')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $stageDir
}
Copy-Item -LiteralPath (Join-Path $root 'scripts\configure-firewall.ps1') -Destination $stageDir

$zipPath = Join-Path $distDir "MirrorDeck-$Version-win-x64-portable.zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal
Write-Output "Created portable package: $zipPath"
