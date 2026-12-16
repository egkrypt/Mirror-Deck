<#
.SYNOPSIS
    Invokes scripts/build-android-native-deps.sh on Windows via Git Bash (with Perl, MSYS make, and NDK 27).
#>
param(
    [string[]]$Abis = @('armeabi-v7a', 'arm64-v8a', 'x86_64')
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'setup-android-toolchain.ps1') -SkipDownload

$msysBin = Join-Path $repoRoot '.deps\msys64\usr\bin'
$msysBash = Join-Path $msysBin 'bash.exe'
$msysPacman = Join-Path $msysBin 'pacman.exe'
if (!(Test-Path -LiteralPath $msysBash)) {
    throw "MSYS2 bash not found at $msysBash."
}
if (!(Test-Path -LiteralPath (Join-Path $msysBin 'perl.exe')) -and (Test-Path -LiteralPath $msysPacman)) {
    Write-Host 'Installing full Perl into .deps/msys64 for OpenSSL Configure...'
    & $msysBash -lc 'pacman -Sy --noconfirm --needed perl >/dev/null'
    if ($LASTEXITCODE -ne 0) { throw "Failed to install MSYS2 perl (exit $LASTEXITCODE)" }
}

$env:PATH = "$msysBin;$env:PATH"
$env:MSYS2_PATH_TYPE = 'inherit'
$env:CHERE_INVOKING = '1'

& $msysBash 'scripts/build-android-native-deps.sh' @Abis
if ($LASTEXITCODE -ne 0) {
    throw "build-android-native-deps.sh failed with exit code $LASTEXITCODE"
}
