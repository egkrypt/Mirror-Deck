$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot/dev-env.ps1"
Push-Location $root
try {
    Write-Output "=== 1. Build x64 & ARM64 .NET projects ==="
    & .\.dotnet\dotnet.exe build .\src\MirrorDeck.Receiver\MirrorDeck.Receiver.csproj -c Release -a x64
    if ($LASTEXITCODE) { throw "x64 .NET build failed" }
    & .\.dotnet\dotnet.exe build .\src\MirrorDeck.Receiver\MirrorDeck.Receiver.csproj -c Release -a arm64
    if ($LASTEXITCODE) { throw "ARM64 .NET build failed" }

    foreach ($project in 'src/MirrorDeck.App','tests/MirrorDeck.Core.Tests','tests/MirrorDeck.App.Tests') {
        if ($project.StartsWith('src')) { & .\.dotnet\dotnet.exe build $project -c Release -r win-x64 }
        else { & .\.dotnet\dotnet.exe run --project $project -c Release }
        if ($LASTEXITCODE) { throw "Failed $project" }
    }
    Write-Output "=== 2. Build & stage MirrorDeck.Native (x64) ==="
    .\scripts\build-native.ps1

    Write-Output "=== 3. C# Unit Tests ==="
    & .\.dotnet\dotnet.exe run --project .\tests\MirrorDeck.Tests\MirrorDeck.Tests.csproj -c Release
    if ($LASTEXITCODE) { throw "C# unit tests failed" }

    Write-Output "=== 4. Native C++ Tests (Replay, Resize, SW fallback, AirPlay loopback, DNS-SD) ==="
    $replayDir = Join-Path $root 'artifacts\replay-fixtures'
    if (Test-Path $replayDir) {
        & .\artifacts\native-x64\MirrorDeck.NativeTests.exe $replayDir
    } else {
        & .\artifacts\native-x64\MirrorDeck.NativeTests.exe
    }
    if ($LASTEXITCODE) { throw "Native C++ tests failed" }

    Write-Output "=== 5. Parser & Packet Fuzz Smoke (22,000 malformed inputs) ==="
    & .\artifacts\native-x64\MirrorDeck.FuzzSmoke.exe
    if ($LASTEXITCODE) { throw "Fuzz smoke failed" }

    $app = Join-Path $root 'src\MirrorDeck.Receiver\bin\Release\net10.0-windows10.0.19041.0\win-x64\MirrorDeck.Receiver.exe'
    Write-Output "=== 6. WPF Smoke Test ==="
    $p = Start-Process -FilePath $app -ArgumentList '--smoke' -PassThru
    if (!$p.WaitForExit(15000) -or $p.ExitCode -ne 0) { throw "WPF smoke failed" }
    Write-Output "WPF Smoke PASSED."

    Write-Output "=== 7. Isolated Engine 4K60 H.264/H.265 + Failure Tests ==="
    .\spikes\test-engine.ps1

    Write-Output "=== 8. Live Engine Automatic Crash Recovery ==="
    $recReport = Join-Path $root 'artifacts\engine\recovery-result.txt'
    if (Test-Path $recReport) { Remove-Item $recReport }
    $p2 = Start-Process -FilePath $app -ArgumentList '--engine-recovery-test', ('"' + $recReport + '"') -WindowStyle Hidden -PassThru
    if (!$p2.WaitForExit(20000)) { Stop-Process -Id $p2.Id -Force; throw "Recovery test timed out" }
    Get-Content $recReport
    if ($p2.ExitCode -ne 0) { throw "Recovery test failed" }

    & .\.dotnet\dotnet.exe run --project tests/MirrorDeck.WindowTests -c Release
    if ($LASTEXITCODE) { throw 'Player checks failed' }
    & ./scripts/stage-preview.ps1 -SkipNative
    $preview = Join-Path $root 'artifacts/1.2/preview/MirrorDeck.App.exe'
    foreach ($argsList in @('--smoke', '--smoke --linux-layout', '--smoke --test-viewer', '--airplay-loopback-test')) {
        $test = Start-Process -FilePath $preview -ArgumentList $argsList -WindowStyle Hidden -PassThru
        if (!$test.WaitForExit(75000) -or $test.ExitCode -ne 0) { throw "Desktop smoke failed $argsList" }
    }
    Write-Output "`nALL AUTOMATED CHECKS PASSED."
} finally {
    Pop-Location
}
