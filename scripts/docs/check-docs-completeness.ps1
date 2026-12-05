param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$src = Join-Path $root 'src'
$docsPackages = Join-Path $root 'docs/packages'
$index = Join-Path $root 'docs/packages.md'
$fail = @()

$projects = Get-ChildItem $src -Directory | ForEach-Object {
  $csproj = Join-Path $_.FullName ($_.Name + '.csproj')
  if (-not (Test-Path $csproj)) { return }
  $text = Get-Content $csproj -Raw
  if ($text -match '<IsPackable>\s*false\s*</IsPackable>') { return }
  $_.Name
} | Sort-Object

if ($projects.Count -ne 32) { $fail += "Expected 32 packable packages, found $($projects.Count)." }

foreach ($p in $projects) {
  $slug = ($p.ToLowerInvariant().Replace('.','-')) + '.md'
  $page = Join-Path $docsPackages $slug
  if (-not (Test-Path $page)) { $fail += "Missing docs page: docs/packages/$slug"; continue }
  $content = Get-Content $page -Raw
  $required = @("# $p","## When to use","## Install","## Target frameworks","## Dependencies","## Package guide","## Links")
  foreach ($h in $required) {
    if ($content -notmatch [regex]::Escape($h)) { $fail += "Missing heading '$h' in docs/packages/$slug" }
  }
  $indexText = Get-Content $index -Raw
  $needle = [char]96 + $p + [char]96
  if ($indexText -notmatch [regex]::Escape($needle)) { $fail += "Package missing from docs/packages.md: $p" }
}

if ($fail.Count -gt 0) {
  $fail | ForEach-Object { Write-Error $_ }
  exit 1
}
Write-Output "Docs completeness OK: $($projects.Count) packages."
