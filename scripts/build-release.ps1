# PowerShell 7. Run after the x64 native build. See docs/BUILD.md.
[CmdletBinding()]
param([string]$Compiler, [switch]$SkipSource)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$version = '1.0.0-beta.1'
$work = Join-Path $root ('artifacts/release-' + [guid]::NewGuid().ToString('N'))
$stage = (New-Item -Type Directory -Path "$work/app" -Force).FullName
$out = (New-Item -Type Directory -Path "$work/files").FullName
$licenses = (New-Item -Type Directory -Path "$stage/licenses").FullName
if (!$Compiler) { $Compiler = "$root/.deps/InnoTool/tools/ISCC.exe" }
if (!(Test-Path $Compiler) -or (Get-AuthenticodeSignature $Compiler).Status -ne 'Valid') { throw 'Use a signed Inno Setup compiler.' }
$dotnet = if (Test-Path .dotnet/dotnet.exe) { "$root/.dotnet/dotnet.exe" } else { 'dotnet.exe' }

foreach ($project in 'App','Engine') {
    $dest = "$work/publish-$project"
    & $dotnet publish "src/MirrorDeck.$project/MirrorDeck.$project.csproj" -r win-x64 -c Release --self-contained false -p:AppHostRelativeDotNet=runtime -p:AppHostDotNetSearch=AppRelative -o $dest
    if ($LASTEXITCODE) { throw "Failed to publish $project" }
    Get-ChildItem $dest -File | Where-Object { $_.Name -match '^(MirrorDeck\.(App|Core|Engine|Interop|Miracast)|Microsoft\.Windows\.SDK\.NET|WinRT\.Runtime|System\.Security\.Cryptography\.ProtectedData)\.(dll|exe|deps\.json|runtimeconfig\.json)$' } |
        Copy-Item -Destination $stage -Force
}
foreach ($file in 'MirrorDeck.Native','avcodec-61','avformat-61','avutil-59','swresample-5','libcrypto-3-x64','libssl-3-x64','libplist-2.0','libgcc_s_seh-1','libstdc++-6','libwinpthread-1') {
    Copy-Item "artifacts/native-x64/$file.dll" $stage
}
foreach ($item in 'LICENSE','README.md','CHANGELOG.md','SECURITY.md','THIRD_PARTY_NOTICES.md','scripts/configure-firewall.ps1') { Copy-Item $item $stage }
New-Item -Type Directory "$stage/docs" | Out-Null
foreach ($item in 'TUTORIAL.md','TESTING.md','BUILD.md','images') { Copy-Item "docs/$item" "$stage/docs" -Recurse }
Copy-Item .deps/UxPlay/LICENSE "$licenses/UxPlay.txt"
Copy-Item .deps/UxPlay/lib/llhttp/LICENSE-MIT "$licenses/llhttp.txt"
Copy-Item .deps/ffmpeg-7.1.6/COPYING.LGPLv2.1 "$licenses/LGPL-2.1.txt"
Copy-Item .deps/msys64/ucrt64/share/licenses/openssl/LICENSE "$licenses/OpenSSL.txt"
Copy-Item .deps/msys64/ucrt64/share/licenses/libwinpthread/COPYING "$licenses/winpthreads.txt"
Copy-Item .deps/msys64/ucrt64/share/licenses/libgcc/COPYING.RUNTIME "$licenses/GCC-exception.txt"
Copy-Item .deps/InnoTool/tools/license.txt "$licenses/Inno-Setup.txt"
Copy-Item .deps/CsWinRT-LICENSE "$licenses/CsWinRT.txt"

# A private, versioned runtime allows an offline, per-user installation.
$runtime = @{
    'dotnet-runtime-win-x64.zip' = '49d59abed15d08c1369a9b8b4441dc472ef95a915d38c0c1090d0b2d6b5fa9e430cf4e6a410629afeab54dac4b3b0d102ebcdc07ae3930f5954dcf8fe0c30858'
    'windowsdesktop-runtime-win-x64.zip' = '081637c3a6da892d79d44b7590bbfb5d773788999b91b56dc3a944bc292f5c52a158861b3d71f685037702604aec89e48b2d938407d44b582eb80513de361a76'
}
foreach ($name in $runtime.Keys) {
    $zip = Join-Path $root ".deps/$name"
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA512).Hash -ne $runtime[$name]) { throw "Invalid $name" }
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, "$stage/runtime", $true)
}
$unexpected = Get-ChildItem $stage -Recurse -File | Where-Object { $_.Name -match '\.(key|pem|log|pdb|pfx|dmp)$|^(settings|history|trusted-devices|player)\.json$' }
if ($unexpected) { throw 'Unexpected files in staging area.' }

& $Compiler "/DVersion=$version" "/DStage=$stage" "/DOutput=$out" /Qp installer/MirrorDeck.iss
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
[IO.Compression.ZipFile]::CreateFromDirectory($stage,"$out/MirrorDeck-$version-portable.zip")
if (!$SkipSource) {
    $source = "$out/MirrorDeck-$version-source.zip"
    git archive --format=zip --output=$source HEAD
    if ($LASTEXITCODE) { throw 'Git archive failed' }
    $archive = [IO.Compression.ZipFile]::Open($source,'Update')
    try {
        $up = (Resolve-Path 'artifacts/upstream').Path
        foreach ($component in 'ffmpeg-7.1.6.tar.xz','libplist-2.7.0.tar.bz2','openssl-3.6.5.tar.gz','UxPlay-dcbeb07.zip','mingw-w64-libplist','mingw-w64-openssl','mingw-w64-winpthreads') {
            foreach ($file in Get-ChildItem -LiteralPath "$up/$component" -File -Recurse) {
                $relative = [IO.Path]::GetRelativePath($up,$file.FullName).Replace('\','/')
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$file.FullName,"third_party_sources/$relative",'NoCompression') | Out-Null
            }
        }
    } finally { $archive.Dispose() }
}
Get-ChildItem $out -File | Sort-Object Name | ForEach-Object { (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name } | Set-Content -LiteralPath "$out/SHA256SUMS.txt" -Encoding ascii
Set-Content artifacts/last-release.txt $out
Write-Output $out
