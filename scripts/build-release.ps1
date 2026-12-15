# Run in the trusted release workflow after the Windows native build.
[CmdletBinding()]
param([switch]$Source)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$version = '1.2.0-beta.1'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Use stage-preview.ps1 for local builds.' }
$out = (New-Item -ItemType Directory -Path artifacts/packages -Force).FullName
$stage = (New-Item -ItemType Directory -Path artifacts/windows-stage).FullName
$licenses = (New-Item -ItemType Directory -Path "$stage/licenses").FullName

function Get-VerifiedFile([string]$Url,[string]$Destination,[string]$Hash) {
    & curl.exe --retry 3 --proto '=https' --proto-redir '=https' -fsSL $Url -o $Destination
    if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $Destination).Hash -ne $Hash) { throw "Invalid download $Destination" }
}

foreach ($name in 'Receiver','Engine','App') {
    dotnet publish "src/MirrorDeck.$name" -c Release -r win-x64 --self-contained true -o $stage
    if ($LASTEXITCODE) { throw "Publish failed $name" }
    $runtime = Get-Content "$stage/MirrorDeck.$name.runtimeconfig.json" -Raw | ConvertFrom-Json
    if ('10.0.16' -notin $runtime.runtimeOptions.includedFrameworks.version) { throw 'Unexpected runtime' }
}
foreach ($file in 'MirrorDeck.Native','avcodec-61','avformat-61','avutil-59','swresample-5','libcrypto-3-x64','libssl-3-x64','libplist-2.0','libgcc_s_seh-1','libstdc++-6','libwinpthread-1') {
    Copy-Item "artifacts/native-x64/$file.dll" $stage
}
Copy-Item -LiteralPath LICENSE, README.md, CHANGELOG.md, PRIVACY.md, SECURITY.md, THIRD_PARTY_NOTICES.md, THIRD-PARTY-NOTICES.md, scripts/configure-firewall.ps1 -Destination $stage
New-Item -Type Directory "$stage/docs" | Out-Null
Copy-Item -LiteralPath docs/TOOLS.md, docs/releases/v1.2.0-beta.1.md, docs/dev/TEST_CHECKLIST.md -Destination "$stage/docs"
Get-VerifiedFile 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/7.1.1/tools.innosetup.7.1.1.nupkg' '.deps/inno.zip' '116CC1548C861F2F9BB9AEF9B3017ED834E49804B6435853A8B6BA2E8F76BA67'
Expand-Archive .deps/inno.zip -DestinationPath .deps/InnoTool
$compiler = "$root/.deps/InnoTool/tools/ISCC.exe"
if ((Get-AuthenticodeSignature $compiler).Status -ne 'Valid') { throw 'Unsigned compiler' }
Copy-Item .deps/InnoTool/tools/license.txt "$licenses/Inno-Setup.txt"
Copy-Item .deps/UxPlay/LICENSE "$licenses/UxPlay.txt"
Copy-Item .deps/UxPlay/lib/llhttp/LICENSE-MIT "$licenses/llhttp.txt"
Copy-Item .deps/ffmpeg-7.1.6/COPYING.LGPLv2.1 "$licenses/LGPL-2.1.txt"
Copy-Item "$env:UCRT_ROOT/share/licenses/openssl/LICENSE" "$licenses/OpenSSL.txt"
Copy-Item '.deps/winpthreads/ucrt64/share/licenses/libwinpthread/COPYING' "$licenses/winpthreads.txt"
Copy-Item "$env:UCRT_ROOT/share/licenses/libgcc/COPYING.RUNTIME" "$licenses/GCC-exception.txt"
Copy-Item .deps/nuget/avalonia.angle.windows.natives/*/LICENSE "$licenses/ANGLE.txt"
Copy-Item .deps/nuget/skiasharp/*/LICENSE.txt "$licenses/SkiaSharp.txt"
Copy-Item .deps/nuget/harfbuzzsharp/*/LICENSE.txt "$licenses/HarfBuzzSharp.txt"
foreach ($pack in 'microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64') {
    Get-ChildItem ".deps/nuget/$pack/10.0.16" -File | Where-Object Name -Match 'LICENSE|NOTICES' | ForEach-Object {
        Copy-Item $_.FullName "$licenses/$pack-$($_.Name)"
    }
}
Get-VerifiedFile 'https://raw.githubusercontent.com/microsoft/CsWinRT/master/LICENSE' "$licenses/CsWinRT.txt" '9906940F61B1F0B533FA7D99BAF55178B2808FBE113EA51DFBFAD8572CCD5F2B'

if (Get-ChildItem $stage -Recurse -File | Where-Object Name -Match '\.(key|pem|log|pdb|pfx|dmp)$|^(settings|history|trusted-devices|player)\.json$|^(adb|scrcpy)\.exe$') {
    throw 'Unexpected files in staging area.'
}

function Set-ReleaseSignature([string]$File) {
    if (!$env:WINDOWS_SIGN_PFX) { return }
    $password = ConvertTo-SecureString $env:WINDOWS_SIGN_PASSWORD -AsPlainText -Force
    $bytes = [Convert]::FromBase64String($env:WINDOWS_SIGN_PFX)
    $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes, $password)
    try {
        $result = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
        if ($result.Status -ne 'Valid') { throw "Signing failed $File" }
    } finally { $cert.Dispose(); [Array]::Clear($bytes,0,$bytes.Length) }
}
foreach ($name in 'Receiver','Engine','App') { Set-ReleaseSignature "$stage/MirrorDeck.$name.exe" }
& $compiler "/DVersion=$version" "/DStage=$stage" "/DOutput=$out" /Qp installer/MirrorDeck.iss
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
Set-ReleaseSignature "$out/MirrorDeck-$version-Setup.exe"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,"$out/MirrorDeck-$version-win-x64.zip")
if ($Source) {
    $tag = "v$version"
    $tagCommit = git rev-parse --verify "refs/tags/$tag^{commit}"
    if ($LASTEXITCODE -or !$tagCommit -or $tagCommit -ne (git rev-parse HEAD)) { throw 'Require exact tag.' }
    $sourceZip = "$out/MirrorDeck-$version-source.zip"
    git archive --format=zip --output=$sourceZip $tag
    if ($LASTEXITCODE) { throw 'Git archive failed' }
    # Reuse only the checked corresponding third-party sources for the unchanged native dependencies.
    Get-VerifiedFile 'https://github.com/egkrypt/Mirror-Deck/releases/download/v1.0.0-beta.1/MirrorDeck-1.0.0-beta.1-source.zip' '.deps/upstream.zip' 'e9b8dd433168ded5c7dfc8895673ba8ed84b663692fd0f759f63f3b6a05c1ae4'
    $up = [IO.Compression.ZipFile]::OpenRead("$root/.deps/upstream.zip")
    $archive = [IO.Compression.ZipFile]::Open($sourceZip,'Update')
    try {
        foreach ($entry in $up.Entries | Where-Object { $_.FullName.StartsWith('third_party_sources/') -and $_.Name }) {
            $to = $archive.CreateEntry($entry.FullName).Open()
            $from = $entry.Open()
            try { $from.CopyTo($to) } finally { $from.Dispose(); $to.Dispose() }
        }
    } finally { $archive.Dispose(); $up.Dispose() }
}
