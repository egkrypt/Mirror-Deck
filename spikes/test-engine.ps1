param([string] $ArtifactsDirectory, [string] $AppPath)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$ArtifactsDirectory) { $ArtifactsDirectory = Join-Path $root 'artifacts\phase0' }
$fixtures = (Resolve-Path -LiteralPath $ArtifactsDirectory).Path
if (!$AppPath) { $AppPath = Join-Path $root 'src\MirrorDeck.Receiver\bin\Release\net10.0-windows10.0.19041.0\win-x64\MirrorDeck.Receiver.exe' }
$app = (Resolve-Path -LiteralPath $AppPath).Path
$output = (New-Item -ItemType Directory -Force -Path (Join-Path $root 'artifacts\engine')).FullName

function Start-PlaybackCheck([string] $File, [string] $Report) {
    if (Test-Path -LiteralPath $Report) { Remove-Item -LiteralPath $Report }
    Start-Process -FilePath $app -ArgumentList '--play-test', ('"' + $File + '"'), ('"' + $Report + '"') -WindowStyle Hidden -PassThru
}

function Confirm-PlaybackResult($Process, [string] $Report, [int] $ExitCode, [string] $Pattern) {
    if (!$Process.WaitForExit(25000)) {
        Stop-Process -Id $Process.Id
        throw "Playback check timed out. Expected $Report."
    }
    $message = Get-Content -LiteralPath $Report -Raw
    Write-Output $message
    if ($Process.ExitCode -ne $ExitCode -or $message -notmatch $Pattern) {
        throw "Unexpected playback check result. Expected exit $ExitCode and '$Pattern'."
    }
    if (Get-CimInstance Win32_Process -Filter "ParentProcessId=$($Process.Id) AND Name='MirrorDeck.Engine.exe'") {
        throw 'The playback worker remained active after the app exited.'
    }
}

foreach ($codec in @('h264', 'hevc')) {
    $report = Join-Path $output "$codec-result.txt"
    $process = Start-PlaybackCheck (Join-Path $fixtures "$codec-4k60.mp4") $report
    Confirm-PlaybackResult $process $report 0 '240/240 frames presented'
}

$report = Join-Path $output 'missing-result.txt'
$process = Start-PlaybackCheck (Join-Path $output 'missing-test-file.mp4') $report
Confirm-PlaybackResult $process $report 1 'Playback failed\. Open file'

$report = Join-Path $output 'terminated-worker-result.txt'
$process = Start-PlaybackCheck (Join-Path $fixtures 'hevc-4k60-counters.mp4') $report
$deadline = [DateTime]::UtcNow.AddSeconds(5)
do {
    $worker = Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) AND Name='MirrorDeck.Engine.exe'"
    if ($worker) { break }
    Start-Sleep -Milliseconds 150
} while (!$process.HasExited -and [DateTime]::UtcNow -lt $deadline)
if (!$worker) { throw 'A child engine was not found in the playback app.' }

Start-Sleep -Milliseconds 750
Stop-Process -Id $worker.ProcessId
Confirm-PlaybackResult $process $report 1 'Playback failed\. The engine connection ended\.'
