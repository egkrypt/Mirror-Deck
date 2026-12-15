#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pages = @(Get-ChildItem -LiteralPath (Join-Path $root 'docs/wiki') -File -Filter '*.md')
$sidebar = Get-Content -LiteralPath (Join-Path $root 'docs/wiki/_Sidebar.md') -Raw
$links = 0
foreach ($required in 'Home', '_Sidebar', '_Footer', 'Creating-a-Theme', 'Creating-a-Layout') {
    if ($required -cnotin $pages.BaseName) { throw "Missing $required" }
}
foreach ($page in $pages) {
    if ($page.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $page" }
    $body = Get-Content -LiteralPath $page.FullName -Raw
    if ([string]::IsNullOrWhiteSpace($body)) { throw "Empty page $page" }
    if (!$page.BaseName.StartsWith('_') -and !$sidebar.Contains($page.BaseName + ']]')) {
        throw "Missing sidebar entry for $($page.BaseName)"
    }
    foreach ($m in [regex]::Matches($body, '\[\[([^\]]+)\]\]')) {
        $target = $m.Groups[1].Value.Split('|')[-1].Replace(' ', '-')
        if ($target -cnotin $pages.BaseName) { throw "Unknown target in $page -> $target" }
        $links++
    }
    if ($page.BaseName -match '^Creating-a-(Theme|Layout)$') {
        $name = $Matches[1].ToLowerInvariant()
        $json = [regex]::Match($body, '(?s)```json\s*(.*?)```').Groups[1].Value
        if (!(Test-Json -Json $json -SchemaFile (Join-Path $root "docs/schemas/$name.schema.json"))) {
            throw "Invalid example $name"
        }
    }
}
Write-Output "Checked $($pages.Count) wiki files, $links internal links and both JSON examples."
