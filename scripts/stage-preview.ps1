# Developer preview only. The release workflow creates distribution artifacts.
param([switch]$SkipNative)
. "$PSScriptRoot/dev-env.ps1"
Push-Location $repoRoot
try {
    $dest = "artifacts/1.2/preview"
    foreach ($project in 'Engine','Receiver','App') {
        dotnet publish "src/MirrorDeck.$project" -r win-x64 --self-contained true -c Release -o $dest
        if ($LASTEXITCODE) { throw "Publish failed for $project" }
    }
    if (!$SkipNative) { & ./scripts/build-native.ps1 -SkipStage }
    foreach ($file in 'MirrorDeck.Native','avcodec-61','avformat-61','avutil-59','swresample-5','libcrypto-3-x64','libssl-3-x64','libplist-2.0','libgcc_s_seh-1','libstdc++-6','libwinpthread-1') {
        Copy-Item -LiteralPath "artifacts/native-x64/$file.dll" -Destination $dest -Force
    }
    Copy-Item -LiteralPath 'scripts/configure-firewall.ps1' -Destination $dest
    Copy-Item -LiteralPath LICENSE, PRIVACY.md, SECURITY.md, THIRD_PARTY_NOTICES.md, THIRD-PARTY-NOTICES.md -Destination $dest
    New-Item -ItemType Directory -Path "$dest/docs" -Force | Out-Null
    Copy-Item -LiteralPath docs/TOOLS.md, docs/RELEASE-NOTES-1.1.0-beta.1.md, docs/TEST-REPORT-1.1.md -Destination "$dest/docs"
    Write-Output "Preview staged in $dest"
} finally { Pop-Location }
