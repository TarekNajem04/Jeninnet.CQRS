#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$src = Join-Path $root 'src'
$docsPackages = Join-Path $root 'docs/packages'
$index = Join-Path $root 'docs/packages.md'
$props = Join-Path $root 'Directory.Build.props'
$fail = @()

$versionMatch = [regex]::Match((Get-Content $props -Raw), '<Version>(?<version>[^<]+)</Version>')
if (-not $versionMatch.Success) {
    Write-Error "Could not read the product version from Directory.Build.props."
    exit 1
}
$version = $versionMatch.Groups['version'].Value.Trim()

$projects = Get-ChildItem $src -Directory | ForEach-Object {
  $csproj = Join-Path $_.FullName ($_.Name + '.csproj')
  if (-not (Test-Path $csproj)) { return }
  $text = Get-Content $csproj -Raw
  if ($text -match '<IsPackable>\s*false\s*</IsPackable>') { return }
  $_.Name
} | Sort-Object

if ($projects.Count -ne 41) { $fail += "Expected 41 packable packages, found $($projects.Count)." }

$indexText = Get-Content $index -Raw
$indexRows = [regex]::Matches($indexText, '(?m)^\|\s*`Jeninnet\.CQRS[^`]*`\s*\|').Count
if ($indexRows -ne $projects.Count) {
  $fail += "docs/packages.md has $indexRows package rows; expected $($projects.Count)."
}

foreach ($p in $projects) {
  $slug = ($p.ToLowerInvariant().Replace('.','-')) + '.md'
  $page = Join-Path $docsPackages $slug
  if (-not (Test-Path $page)) { $fail += "Missing docs page: docs/packages/$slug"; continue }

  $content = Get-Content $page -Raw
  $required = @(
    "# $p",
    "## When to use",
    "## Install",
    "## Target frameworks",
    "## Dependencies",
    "## Package guide",
    "## Related packages",
    "## Links"
  )
  foreach ($h in $required) {
    if ($content -notmatch [regex]::Escape($h)) { $fail += "Missing heading '$h' in docs/packages/$slug" }
  }

  $install = if ($p -eq 'Jeninnet.CQRS.Cli') {
    "dotnet tool install --global $p --version $version"
  }
  else {
    "dotnet add package $p --version $version"
  }

  if ($content -notmatch [regex]::Escape($install)) {
    $fail += "docs/packages/$slug does not contain the current install command: $install"
  }

  if ($content -notmatch '\[API reference\]\(') {
    $fail += "docs/packages/$slug has no API reference link."
  }

  if ($content -notmatch [regex]::Escape("https://www.nuget.org/packages/$p/")) {
    $fail += "docs/packages/$slug has no NuGet package link."
  }

  $guideIndex = $content.IndexOf('## Package guide', [StringComparison]::Ordinal)
  if ($guideIndex -ge 0 -and -not $content.Substring($guideIndex).Contains('```')) {
    $fail += "docs/packages/$slug has no quick-start code block under '## Package guide'."
  }

  $tfms = [regex]::Match($content, '## Target frameworks\s*\r?\n\s*`(?<tfms>[^`]+)`')
  if (-not $tfms.Success -or $tfms.Groups['tfms'].Value -notmatch 'net') {
    $fail += "docs/packages/$slug has an empty or invalid target-framework section."
  }

  $readme = Join-Path $src "$p/README.md"
  if (-not (Test-Path $readme)) {
    $fail += "Missing package README: src/$p/README.md"
  }
  else {
    $readmeText = Get-Content $readme -Raw
    if ($readmeText -notmatch "^# $([regex]::Escape($p))\r?\n") {
      $fail += "src/$p/README.md does not start with '# $p'."
    }

    $readmeInstall = [regex]::Match($readmeText, "dotnet add package $([regex]::Escape($p)) --version (?<version>[^\s`]+)")
    if ($readmeInstall.Success -and $readmeInstall.Groups['version'].Value -ne $version) {
      $fail += "src/$p/README.md installs version $($readmeInstall.Groups['version'].Value); expected $version."
    }
  }

  $needle = [char]96 + $p + [char]96
  if ($indexText -notmatch [regex]::Escape($needle)) { $fail += "Package missing from docs/packages.md: $p" }
  if ($indexText -notmatch [regex]::Escape("https://www.nuget.org/packages/$p/")) {
    $fail += "docs/packages.md has no NuGet link for $p."
  }
}

if ($fail.Count -gt 0) {
  $fail | ForEach-Object { Write-Error $_ }
  exit 1
}
Write-Output "Docs completeness OK: $($projects.Count) packages at version $version."
