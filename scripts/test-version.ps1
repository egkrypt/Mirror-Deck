# Verify the identifiers that go into the staged binaries, installers and GitHub release.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$props = ([xml](Get-Content -Raw -LiteralPath "$root/src/Directory.Build.props")).Project.PropertyGroup
$version = $props.Version
if ($version -notmatch '^(\d+\.\d+\.\d+)-beta\.(\d+)$') { throw "Unexpected beta version $version" }
$numeric = "$($Matches[1]).0"
$debian = $version.Replace('-', '~')
if ($props.InformationalVersion -ne $version -or $props.AssemblyVersion -ne $numeric -or $props.FileVersion -ne $numeric) {
    throw 'Assembly versions disagree.'
}
$checks = @{
    'src/MirrorDeck.Core/Updates.cs' = @('Current = "' + $version + '"')
    'src/MirrorDeck.Receiver/MainWindow.xaml' = @($version)
    'installer/MirrorDeck.iss' = @($version, "AppVersion=$numeric", "VersionInfoVersion=$numeric", "VersionInfoProductVersion=$numeric")
    'installer/wix/MirrorDeck.wxs' = @("Version=`"$numeric`"")
    'installer/msix/Package.appxmanifest' = @("Version=`"$numeric`"")
    'scripts/build-release.ps1' = @("version = '$version'", "docs/releases/v$version.md")
    'scripts/stage-preview.ps1' = @("docs/releases/v$version.md")
    'scripts/package-linux.sh' = @("version=$version", "Version: $debian", "mirrordeck_${debian}_amd64.deb", "docs/releases/v$version.md")
    '.github/workflows/ci.yml' = @("refs/tags/v$version", "base=MirrorDeck-$version", "mirrordeck_${debian}_amd64.deb", "docs/releases/v$version.md")
    "docs/releases/v$version.md" = @($version)
    'CHANGELOG.md' = @("## $version")
}
foreach ($path in $checks.Keys) {
    $body = Get-Content -LiteralPath (Join-Path $root $path) -Raw
    foreach ($token in $checks[$path]) {
        if (!$body.Contains($token)) { throw "Missing '$token' in $path" }
    }
}
Write-Output "Release metadata matches $version ($numeric)."
