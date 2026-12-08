#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#

<#
.SYNOPSIS
    Generates the README reliability badges from repository facts.

.DESCRIPTION
    This script renders:
      - frameworks.svg: RuntimeTargetFrameworks from Directory.Build.props.
      - packages.svg:   count of packable src projects.
      - architecture.svg: parity shipped/total rows when the maintainer-only
        parity ledger is available.

    No badge is hand-written. The parity badge is skipped, with a warning, when
    the private matrix/ledger is absent (for example in a public checkout).

    Use -SkipBuild to re-render from the current repository state without a build.
#>

[CmdletBinding()]
param(
    [switch]
    $SkipBuild
)

$ErrorActionPreference = "Stop"

function Find-RepositoryRoot {
    param(
        [Parameter(Mandatory)]
        [string]$StartPath
    )

    $current = (Get-Item -LiteralPath $StartPath).FullName

    while ($true) {
        $solutionFile = Get-ChildItem -Path $current -File -Filter "*.sln*" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($solutionFile) {
            return $current
        }

        $parent = [System.IO.Directory]::GetParent($current)
        if ($null -eq $parent) {
            throw "Unable to locate repository root. No solution file was found."
        }

        $current = $parent.FullName
    }
}

function New-Badge {
    param(
        [Parameter(Mandatory)]
        [string]$Label,
        [Parameter(Mandatory)]
        [string]$Value,
        [Parameter(Mandatory)]
        [string]$Color
    )

    $labelWidth = [math]::Max(24, $Label.Length * 6.5 + 10)
    $valueWidth = [math]::Max(24, $Value.Length * 6.5 + 10)
    $totalWidth = [int]$labelWidth + [int]$valueWidth
    $labelX = [int]($labelWidth / 2)
    $valueX = [int]$labelWidth + [int]($valueWidth / 2)

    return @"
<svg xmlns="http://www.w3.org/2000/svg" width="$totalWidth" height="20" role="img" aria-label="${Label}: ${Value}">
  <linearGradient id="s" x2="0" y2="100%"><stop offset="0" stop-color="#bbb" stop-opacity=".1"/><stop offset="1" stop-opacity=".1"/></linearGradient>
  <clipPath id="r"><rect width="$totalWidth" height="20" rx="3" fill="#fff"/></clipPath>
  <g clip-path="url(#r)">
    <rect width="$([int]$labelWidth)" height="20" fill="#555"/>
    <rect x="$([int]$labelWidth)" width="$([int]$valueWidth)" height="20" fill="$Color"/>
    <rect width="$totalWidth" height="20" fill="url(#s)"/>
  </g>
  <g fill="#fff" text-anchor="middle" font-family="Verdana,Geneva,DejaVu Sans,sans-serif" font-size="11">
    <text x="$labelX" y="15" fill="#010101" fill-opacity=".3">$Label</text>
    <text x="$labelX" y="14">$Label</text>
    <text x="$valueX" y="15" fill="#010101" fill-opacity=".3">$Value</text>
    <text x="$valueX" y="14">$Value</text>
  </g>
</svg>
"@
}

function Get-PackableProjectCount {
    param(
        [Parameter(Mandatory)]
        [string]$Root
    )

    $src = Join-Path $Root 'src'
    $count = 0

    foreach ($directory in Get-ChildItem -LiteralPath $src -Directory) {
        $project = Join-Path $directory.FullName ($directory.Name + '.csproj')
        if (-not (Test-Path -LiteralPath $project)) {
            continue
        }

        $text = Get-Content -LiteralPath $project -Raw
        if ($text -match '<IsPackable>\s*false\s*</IsPackable>') {
            continue
        }

        $count += 1
    }

    return [int]$count
}

function Get-ParityBadgeValue {
    param(
        [Parameter(Mandatory)]
        [string]$Root
    )

    $matrix = Join-Path $Root 'private/parity/PEER-FEATURE-MATRIX-2026-12-06.md'
    $ledger = Join-Path $Root 'private/tasks/1.0.0-preview.2/RELEASE-TASK-TABLE.md'
    $gaps = Join-Path $Root 'private/tasks/1.0.0-preview.2/GAP-REGISTER-2026-12-06.md'
    $checker = Join-Path $Root 'scripts/parity/extract-matrix.ps1'

    if (-not (Test-Path -LiteralPath $matrix) -or
        -not (Test-Path -LiteralPath $ledger) -or
        -not (Test-Path -LiteralPath $gaps) -or
        -not (Test-Path -LiteralPath $checker)) {
        Write-Warning "The maintainer-only parity ledger is absent; architecture.svg was not re-rendered."
        return $null
    }

    $output = & $checker -MatrixPath $matrix -IndexPath $ledger -GapRegisterPath $gaps *>&1
    if (-not $?) {
        Write-Warning "The parity checker failed; architecture.svg was not re-rendered."
        return $null
    }

    $text = ($output -join "`n") -replace "`e\[[0-9;]*m", ""
    $shipped = [regex]::Match($text, 'Shipped[^0-9]*(\d+)').Groups[1].Value
    $total = [regex]::Match($text, 'Parity matrix:[^0-9]*(\d+)').Groups[1].Value

    if ([string]::IsNullOrWhiteSpace($shipped) -or [string]::IsNullOrWhiteSpace($total)) {
        Write-Warning "Could not parse parity counts; architecture.svg was not re-rendered."
        return $null
    }

    return "$shipped/$total"
}

$root = Find-RepositoryRoot -StartPath $PSScriptRoot
$buildProps = Join-Path $root "Directory.Build.props"
$solution = Join-Path $root "Jeninnet.CQRS.slnx"
$badgeDirectory = Join-Path $root "badges"

if (-not $SkipBuild) {
    Write-Host "Step 1: build (Release)" -ForegroundColor Cyan
    & dotnet build $solution "-c" "Release" "--nologo" "-v" "q" | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Library build failed."
    }
}

Write-Host "Step 2: read repository facts" -ForegroundColor Cyan

$buildPropsText = Get-Content -LiteralPath $buildProps -Raw
$tfms = [regex]::Match($buildPropsText, '<RuntimeTargetFrameworks>([^<]*)</RuntimeTargetFrameworks>').Groups[1].Value
if ([string]::IsNullOrWhiteSpace($tfms)) {
    throw "RuntimeTargetFrameworks is not defined in Directory.Build.props."
}
$tfms = $tfms.Replace(';', '/')
$packages = Get-PackableProjectCount -Root $root
$parity = Get-ParityBadgeValue -Root $root

Write-Host "Step 3: render badges" -ForegroundColor Cyan

New-Item -ItemType Directory -Force -Path $badgeDirectory | Out-Null

$badges = @{
    "frameworks" = New-Badge -Label "target framework" -Value $tfms -Color "#1f6feb"
    "packages" = New-Badge -Label "packages" -Value "$packages" -Color "#22c55e"
}

if ($parity) {
    $badges["architecture"] = New-Badge -Label "parity" -Value $parity -Color "#8b5cf6"
}

foreach ($entry in $badges.GetEnumerator()) {
    # Here-strings inherit this script's CRLF; badges are LF files (see .gitattributes).
    $svg = $entry.Value -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText((Join-Path $badgeDirectory ($entry.Key + ".svg")), $svg, [System.Text.UTF8Encoding]::new($false))
}

Write-Host ""
Write-Host "Badges written to badges/: $($badges.Keys -join ', ')." -ForegroundColor Green
Write-Host "Frameworks: $tfms; packages: $packages; parity: $($parity ?? 'not available')." -ForegroundColor Green
