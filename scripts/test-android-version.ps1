$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$expectedVersion = '1.2.0-beta.3'
$expectedCode = '1020003'

$checks = @{
    'src/MirrorDeck.AndroidTv/app/build.gradle.kts' = @(
        "versionCode = $expectedCode",
        "versionName = `"$expectedVersion`""
    )
    'src/MirrorDeck.AndroidTv/app/src/main/cpp/CMakeLists.txt' = @(
        "MIRRORDECK_TV_VERSION=`"$expectedVersion`""
    )
    '.github/workflows/android-tv.yml' = @(
        "ANDROID_TV_VERSION: $expectedVersion"
    )
}

foreach ($rel in $checks.Keys) {
    $full = Join-Path $root $rel
    if (!(Test-Path -LiteralPath $full)) { throw "Missing file $rel" }
    $body = [IO.File]::ReadAllText($full, [Text.UTF8Encoding]::new($false))
    foreach ($token in $checks[$rel]) {
        if (!$body.Contains($token)) {
            throw "Missing token '$token' in $rel"
        }
    }
}

Write-Output "Android TV version metadata matches $expectedVersion ($expectedCode)."
