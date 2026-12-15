param(
    [string] $CMake,
    [string] $MinGW,
    [string] $FFmpegRoot,
    [string] $OpenSSLRoot,
    [string] $UxPlayRoot,
    [string] $Configuration = 'Release',
    [switch] $SkipStage
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (!$CMake) {
    $cmd = Get-Command cmake -ErrorAction SilentlyContinue
    if ($cmd) {
        $CMake = $cmd.Source
    } else {
        $vsCmake = Get-Item 'C:\Program Files\Microsoft Visual Studio\*\*\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($vsCmake) { $CMake = $vsCmake.FullName }
    }
}
if (!$CMake) { throw 'CMake not found. Pass -CMake <path> or install CMake.' }

if (!$MinGW) { $MinGW = Join-Path $root '.deps\msys64\ucrt64' }
if (!$FFmpegRoot) { $FFmpegRoot = Join-Path $root '.deps\ffmpeg-install' }
if (!$UxPlayRoot) { $UxPlayRoot = Join-Path $root '.deps\UxPlay' }

$MinGW = (Resolve-Path -LiteralPath $MinGW).Path
$FFmpegRoot = (Resolve-Path -LiteralPath $FFmpegRoot).Path
$UxPlayRoot = (Resolve-Path -LiteralPath $UxPlayRoot).Path
if (!$OpenSSLRoot) { $OpenSSLRoot = $MinGW }
$OpenSSLRoot = (Resolve-Path -LiteralPath $OpenSSLRoot).Path
$bin = Join-Path $MinGW 'bin'
$buildDir = Join-Path $root 'artifacts\native-x64'

$originalPath = $env:PATH
$originalPkgConfigPath = $env:PKG_CONFIG_PATH
try {
    $env:PATH = "$bin;$originalPath"
    $env:PKG_CONFIG_PATH = Join-Path $MinGW 'lib\pkgconfig'

    & $CMake -S (Join-Path $root 'src\MirrorDeck.Native') -B $buildDir -G Ninja `
        -D CMAKE_C_COMPILER=gcc `
        -D CMAKE_CXX_COMPILER=g++ `
        -D CMAKE_BUILD_TYPE=$Configuration `
        "-DFFMPEG_ROOT=$FFmpegRoot" `
        "-DUXPLAY_ROOT=$UxPlayRoot" `
        "-DOPENSSL_ROOT_DIR=$OpenSSLRoot" `
        "-DOPENSSL_CRYPTO_LIBRARY=$OpenSSLRoot/lib/libcrypto.dll.a" `
        "-DOPENSSL_SSL_LIBRARY=$OpenSSLRoot/lib/libssl.dll.a" `
        "-DOPENSSL_INCLUDE_DIR=$OpenSSLRoot/include"
    if ($LASTEXITCODE) { throw 'MirrorDeck.Native CMake configuration failed.' }

    & $CMake --build $buildDir
    if ($LASTEXITCODE) { throw 'MirrorDeck.Native build failed.' }

    $runtime = @(Get-ChildItem -LiteralPath (Join-Path $FFmpegRoot 'bin') -Filter '*.dll' | ForEach-Object FullName)
    $mingwDlls = @(
        'libwinpthread-1.dll', 'libstdc++-6.dll', 'libgcc_s_seh-1.dll',
        'libcrypto-3-x64.dll', 'libssl-3-x64.dll', 'libplist-2.0.dll'
    )
    foreach ($dll in $mingwDlls) {
        $p = if ($dll -like 'libcrypto-*' -or $dll -like 'libssl-*') { Join-Path "$OpenSSLRoot/bin" $dll } else { Join-Path $bin $dll }
        if (Test-Path -LiteralPath $p) { $runtime += $p }
    }

    Copy-Item -LiteralPath $runtime -Destination $buildDir -Force

    if (!$SkipStage) {
        $targets = @(
            (Join-Path $root "src\MirrorDeck.Receiver\bin\$Configuration\net10.0-windows10.0.19041.0\win-x64"),
            (Join-Path $root "src\MirrorDeck.Engine\bin\$Configuration\net10.0-windows10.0.19041.0\win-x64")
        )
        foreach ($dest in $targets) {
            if (Test-Path -LiteralPath $dest) {
                Copy-Item -LiteralPath $runtime -Destination $dest -Force
                Copy-Item -LiteralPath (Join-Path $buildDir 'MirrorDeck.Native.dll') -Destination $dest -Force
            }
        }
    }
    Write-Output "Built MirrorDeck.Native.dll at $buildDir"
} finally {
    $env:PATH = $originalPath
    $env:PKG_CONFIG_PATH = $originalPkgConfigPath
}
