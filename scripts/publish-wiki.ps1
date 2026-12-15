#requires -Version 7.4
[CmdletBinding()]
param(
    [string]$RemoteUrl = 'https://github.com/egkrypt/Mirror-Deck.wiki.git',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'test-wiki.ps1')
$wikiSrc = Join-Path $root 'docs/wiki'
# Preserve the previous clone and any local edits if a retry is needed.
$workDir = Join-Path $root ("artifacts/1.2/wiki-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workDir -Force | Out-Null
git clone -- $RemoteUrl $workDir
if ($LASTEXITCODE) {
    throw 'Could not clone Wiki. Check access and network. If it is empty, create and save Home in the GitHub Wiki tab, then retry.'
}

Push-Location -LiteralPath $workDir
try {
    foreach ($page in Get-ChildItem -LiteralPath $wikiSrc -Filter '*.md' -File) {
        $dest = Join-Path $workDir $page.Name
        if ((Test-Path -LiteralPath $dest) -and
            ((Get-Item -LiteralPath $dest -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to replace linked page $dest"
        }
        Copy-Item -LiteralPath $page.FullName -Destination $dest -Force
        git add -- $page.Name
        if ($LASTEXITCODE) { throw 'Wiki staging failed' }
    }
    git diff --cached --check
    if ($LASTEXITCODE) { throw 'Wiki whitespace check failed' }
    git diff --cached --quiet
    if (!$LASTEXITCODE) { Write-Output 'Wiki already up to date.'; return }
    if ($LASTEXITCODE -ne 1) { throw 'Wiki comparison failed' }
    git diff --cached --stat
    if ($DryRun) { Write-Output "Review the staged changes in $workDir"; return }
    git commit -m 'docs(wiki): sync Mirror Deck guides from docs/wiki'
    if ($LASTEXITCODE) { throw "Wiki commit failed in $workDir. Check your Git author configuration." }
    git push origin HEAD
    if ($LASTEXITCODE) { throw "Wiki push failed. Review $workDir before retrying." }
    Write-Output 'Wiki published.'
}
finally { Pop-Location }
