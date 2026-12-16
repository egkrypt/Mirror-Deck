<#
.SYNOPSIS
    Bootstraps portable JDK 17, Gradle 8.9, Android SDK (API 34), NDK r27, and CMake under .deps/android/
    and exports JAVA_HOME, ANDROID_HOME, ANDROID_SDK_ROOT, GRADLE_USER_HOME, and PATH for the current session.
.PARAMETER SkipDownload
    Skip network downloads and package installation; only configure environment variables and local.properties.
#>
param(
    [switch]$SkipDownload
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$androidDeps = Join-Path $repoRoot '.deps\android'
$jdkBase = Join-Path $androidDeps 'jdk17'
$sdkRoot = Join-Path $androidDeps 'sdk'
$cmdlineLatest = Join-Path $sdkRoot 'cmdline-tools\latest'
$gradleBase = Join-Path $androidDeps 'gradle-8.9'
$gradleHome = Join-Path $androidDeps 'gradle-home'
$tvProjectRoot = Join-Path $repoRoot 'src\MirrorDeck.AndroidTv'

New-Item -ItemType Directory -Force -Path $androidDeps, $jdkBase, $sdkRoot, $gradleBase, $gradleHome | Out-Null

function Resolve-Jdk17Dir {
    param([string]$BaseDir)
    if (!(Test-Path -LiteralPath $BaseDir)) { return $null }
    $javac = Get-ChildItem -LiteralPath $BaseDir -Filter 'javac.exe' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($javac) { return (Split-Path -Parent (Split-Path -Parent $javac.FullName)) }
    return $null
}

if (!$SkipDownload) {
    # 1. Eclipse Temurin JDK 17 (Windows x64)
    $jdkDir = Resolve-Jdk17Dir -BaseDir $jdkBase
    if (!$jdkDir) {
        $jdkZip = Join-Path $androidDeps 'temurin-jdk17-win-x64.zip'
        Write-Host 'Downloading Eclipse Temurin JDK 17 (Windows x64)...'
        $jdkUrl = 'https://api.adoptium.net/v3/binary/latest/17/ga/windows/x64/jdk/hotspot/normal/eclipse?project=jdk'
        & curl.exe -fsSL -L --retry 3 -o $jdkZip $jdkUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to download Temurin JDK 17 from $jdkUrl" }
        & tar.exe -xf $jdkZip -C $jdkBase
        if ($LASTEXITCODE -ne 0) { throw 'Failed to extract Temurin JDK 17 zip' }
        Remove-Item -LiteralPath $jdkZip -Force -ErrorAction SilentlyContinue
        $jdkDir = Resolve-Jdk17Dir -BaseDir $jdkBase
        if (!$jdkDir) { throw "JDK 17 javac.exe not found under $jdkBase after extraction" }
    }

    # 2. Android Command-Line Tools (11076708)
    $sdkmanagerBat = Join-Path $cmdlineLatest 'bin\sdkmanager.bat'
    if (!(Test-Path -LiteralPath $sdkmanagerBat)) {
        $cliZip = Join-Path $androidDeps 'commandlinetools-win.zip'
        $cliStage = Join-Path $androidDeps 'cmdline-stage'
        if (Test-Path -LiteralPath $cliStage) { Remove-Item -LiteralPath $cliStage -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $cliStage, (Join-Path $sdkRoot 'cmdline-tools') | Out-Null
        Write-Host 'Downloading Android Command-Line Tools...'
        $cliUrl = 'https://dl.google.com/android/repository/commandlinetools-win-11076708_latest.zip'
        & curl.exe -fsSL -L --retry 3 -o $cliZip $cliUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to download Android cmdline-tools from $cliUrl" }
        & tar.exe -xf $cliZip -C $cliStage
        if ($LASTEXITCODE -ne 0) { throw 'Failed to extract Android cmdline-tools zip' }
        $extractedInner = Join-Path $cliStage 'cmdline-tools'
        if (!(Test-Path -LiteralPath (Join-Path $extractedInner 'bin\sdkmanager.bat'))) {
            throw "Unexpected cmdline-tools archive layout under $cliStage"
        }
        if (Test-Path -LiteralPath $cmdlineLatest) { Remove-Item -LiteralPath $cmdlineLatest -Recurse -Force }
        Move-Item -LiteralPath $extractedInner -Destination $cmdlineLatest
        Remove-Item -LiteralPath $cliStage, $cliZip -Recurse -Force -ErrorAction SilentlyContinue
    }

    # 3. Gradle 8.9
    $gradleBat = Join-Path $gradleBase 'gradle-8.9\bin\gradle.bat'
    if (!(Test-Path -LiteralPath $gradleBat)) {
        $gradleZip = Join-Path $androidDeps 'gradle-8.9-bin.zip'
        Write-Host 'Downloading Gradle 8.9...'
        $gradleUrl = 'https://services.gradle.org/distributions/gradle-8.9-bin.zip'
        & curl.exe -fsSL -L --retry 3 -o $gradleZip $gradleUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to download Gradle 8.9 from $gradleUrl" }
        & tar.exe -xf $gradleZip -C $gradleBase
        if ($LASTEXITCODE -ne 0) { throw 'Failed to extract Gradle 8.9 zip' }
        Remove-Item -LiteralPath $gradleZip -Force -ErrorAction SilentlyContinue
    }
}

$jdkDir = Resolve-Jdk17Dir -BaseDir $jdkBase
if (!$jdkDir) { throw "JDK 17 not found under $jdkBase. Re-run without -SkipDownload." }

$env:JAVA_HOME = $jdkDir
$env:ANDROID_HOME = $sdkRoot
$env:ANDROID_SDK_ROOT = $sdkRoot
$env:GRADLE_USER_HOME = $gradleHome

$pathAdditions = @(
    (Join-Path $env:JAVA_HOME 'bin'),
    (Join-Path $env:ANDROID_HOME 'platform-tools'),
    (Join-Path $cmdlineLatest 'bin'),
    (Join-Path $gradleBase 'gradle-8.9\bin')
)
$existingParts = $env:PATH -split ';'
$newParts = @()
foreach ($p in $pathAdditions) {
    if ((Test-Path -LiteralPath $p) -and ($existingParts -notcontains $p)) {
        $newParts += $p
    }
}
if ($newParts.Count -gt 0) {
    $env:PATH = ($newParts -join ';') + ';' + $env:PATH
}

if (!$SkipDownload) {
    $sdkmanagerBat = Join-Path $cmdlineLatest 'bin\sdkmanager.bat'
    $requiredPackages = @(
        @{ Path = 'platform-tools'; Spec = 'platform-tools' },
        @{ Path = 'platforms\android-34'; Spec = 'platforms;android-34' },
        @{ Path = 'build-tools\34.0.0'; Spec = 'build-tools;34.0.0' },
        @{ Path = 'ndk\27.2.12479018'; Spec = 'ndk;27.2.12479018' },
        @{ Path = 'cmake\3.22.1'; Spec = 'cmake;3.22.1' }
    )
    $missingSpecs = @()
    foreach ($pkg in $requiredPackages) {
        if (!(Test-Path -LiteralPath (Join-Path $sdkRoot $pkg.Path))) {
            $missingSpecs += $pkg.Spec
        }
    }

    if ($missingSpecs.Count -gt 0) {
        Write-Host 'Accepting Android SDK licenses...'
        (1..40 | ForEach-Object { 'y' }) | & $sdkmanagerBat "--sdk_root=$sdkRoot" --licenses | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'sdkmanager --licenses failed' }

        Write-Host ("Installing Android SDK packages: " + ($missingSpecs -join ', '))
        & $sdkmanagerBat "--sdk_root=$sdkRoot" @missingSpecs
        if ($LASTEXITCODE -ne 0) { throw 'sdkmanager package installation failed' }
    }
}

if (Test-Path -LiteralPath $tvProjectRoot) {
    $sdkEscaped = $sdkRoot -replace '\\', '/'
    $ndkEscaped = (Join-Path $sdkRoot 'ndk\27.2.12479018') -replace '\\', '/'
    $localProps = @(
        '# Generated by scripts/setup-android-toolchain.ps1 (gitignored)',
        "sdk.dir=$sdkEscaped"
    ) -join "`n"
    [IO.File]::WriteAllText((Join-Path $tvProjectRoot 'local.properties'), ($localProps + "`n"), [Text.UTF8Encoding]::new($false))
}

Write-Host "Android TV toolchain ready: JAVA_HOME=$env:JAVA_HOME ANDROID_HOME=$env:ANDROID_HOME"
