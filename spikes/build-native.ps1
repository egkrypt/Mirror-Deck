param(
    [string] $CMake = 'cmake',
    [string] $MinGW,
    [string] $FFmpegRoot,
    [string] $UxPlayRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$MinGW) { $MinGW = Join-Path $root '.deps\msys64\ucrt64' }
if (!$FFmpegRoot) { $FFmpegRoot = Join-Path $root '.deps\ffmpeg-install' }
if (!$UxPlayRoot) { $UxPlayRoot = Join-Path $root '.deps\UxPlay' }
$MinGW = (Resolve-Path -LiteralPath $MinGW).Path
$FFmpegRoot = (Resolve-Path -LiteralPath $FFmpegRoot).Path
$UxPlayRoot = (Resolve-Path -LiteralPath $UxPlayRoot).Path
$bin = Join-Path $MinGW 'bin'
$output = Join-Path $root 'artifacts\phase0'
$native = Join-Path $output 'windows'
$app = Join-Path $root 'src\MirrorDeck.App\bin\Release\net10.0-windows10.0.19041.0\win-x64'
if (!(Test-Path -LiteralPath (Join-Path $app 'MirrorDeck.App.exe'))) {
    throw 'Build the Release x64 WPF app before staging the native playback probe.'
}

$originalPath = $env:PATH
$originalPkgConfigPath = $env:PKG_CONFIG_PATH
try {
    $env:PATH = "$bin;$originalPath"
    $env:PKG_CONFIG_PATH = Join-Path $MinGW 'lib\pkgconfig'

    & $CMake --fresh -S (Join-Path $PSScriptRoot 'windows') -B $native -G Ninja `
        -D CMAKE_CXX_COMPILER=g++ -D CMAKE_BUILD_TYPE=Release "-DFFMPEG_ROOT=$FFmpegRoot"
    if ($LASTEXITCODE) { throw 'Playback and discovery configuration failed.' }
    & $CMake --build $native
    if ($LASTEXITCODE) { throw 'Playback and discovery build failed.' }

    $uxplayBuild = Join-Path $output 'uxplay'
    & $CMake -S (Join-Path $PSScriptRoot 'uxplay') -B $uxplayBuild -G Ninja `
        -D CMAKE_C_COMPILER=gcc -D CMAKE_CXX_COMPILER=g++ -D CMAKE_BUILD_TYPE=Release "-DUXPLAY_ROOT=$UxPlayRoot" `
        "-DOPENSSL_ROOT_DIR=$MinGW" "-DOPENSSL_CRYPTO_LIBRARY=$MinGW/lib/libcrypto.dll.a" `
        "-DOPENSSL_SSL_LIBRARY=$MinGW/lib/libssl.dll.a" "-DOPENSSL_INCLUDE_DIR=$MinGW/include"
    if ($LASTEXITCODE) { throw 'UxPlay core configuration failed.' }
    & $CMake --build $uxplayBuild
    if ($LASTEXITCODE) { throw 'UxPlay core build failed.' }

    $runtime = @(Get-ChildItem -LiteralPath (Join-Path $FFmpegRoot 'bin') -Filter '*.dll' | ForEach-Object FullName)
    $runtime += @('libwinpthread-1.dll', 'libstdc++-6.dll', 'libgcc_s_seh-1.dll') | ForEach-Object { Join-Path $bin $_ }
    Copy-Item -LiteralPath $runtime -Destination $native
    Copy-Item -LiteralPath $runtime -Destination $app
    Copy-Item -LiteralPath (Join-Path $native 'MirrorDeck.PlaybackProbe.dll') -Destination $app
} finally {
    $env:PATH = $originalPath
    $env:PKG_CONFIG_PATH = $originalPkgConfigPath
}
