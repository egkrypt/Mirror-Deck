$repoRoot = Split-Path -Parent $PSScriptRoot
$ErrorActionPreference='Stop'
$env:DOTNET_ROOT=Join-Path $repoRoot '.dotnet'
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME=Join-Path $repoRoot '.deps/cli'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:NUGET_PACKAGES=Join-Path $repoRoot '.deps/nuget'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $repoRoot '.deps/http'
$env:TEMP=Join-Path $repoRoot 'artifacts/temp'
$env:TMP=$env:TEMP
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
New-Item -ItemType Directory -Force $env:TEMP, $env:DOTNET_CLI_HOME, "$repoRoot/artifacts/1.1" | Out-Null
