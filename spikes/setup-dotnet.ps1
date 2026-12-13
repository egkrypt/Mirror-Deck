$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$sdkDirectory = Join-Path $root '.dotnet'
$version = (Get-Content -LiteralPath (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
$hostArchitecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
if ($hostArchitecture -notin 'x64', 'arm64') {
    throw "MirrorDeck builds on Windows x64 or ARM64. Found $hostArchitecture."
}

if (Test-Path -LiteralPath (Join-Path $sdkDirectory "sdk\$version")) {
    Write-Output "Workspace .NET SDK $version is already installed."
    return
}

$metadata = Invoke-RestMethod 'https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json'
$sdk = $metadata.releases | ForEach-Object { $_.sdks } | Where-Object version -eq $version | Select-Object -First 1
$archive = $sdk.files | Where-Object { $_.rid -eq "win-$hostArchitecture" -and $_.name.EndsWith('.zip') } | Select-Object -First 1
if (!$archive) {
    throw "Microsoft's release metadata has no win-$hostArchitecture archive for SDK $version."
}

New-Item -ItemType Directory -Path $sdkDirectory -Force | Out-Null
$download = Join-Path $sdkDirectory 'sdk.download.zip'
try {
    & curl.exe --fail --silent --show-error --location --retry 2 --output $download $archive.url
    if ($LASTEXITCODE -ne 0) {
        throw 'The .NET SDK download failed.'
    }
    if ((Get-FileHash -LiteralPath $download -Algorithm SHA512).Hash -ne $archive.hash) {
        throw 'The .NET SDK download failed SHA-512 verification.'
    }
    & tar.exe -xf $download -C $sdkDirectory
    if ($LASTEXITCODE -ne 0) {
        throw 'The .NET SDK archive could not be extracted.'
    }
} finally {
    if (Test-Path -LiteralPath $download) {
        Remove-Item -LiteralPath $download
    }
}

Write-Output "Installed workspace .NET SDK $version ($hostArchitecture)."
