#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$DocsPath = (Join-Path $PSScriptRoot '../../docs/guides/aot.md'),
    [string[]]$RequireCertified = @()
)

$ErrorActionPreference = 'Stop'
$RequireCertified = @($RequireCertified | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$allowedStatuses = @('Certified', 'Trim-clean', 'Documented exception', 'Outside claim')

$expected = @(
    'Jeninnet.CQRS'
    Get-ChildItem (Join-Path $root 'src') -Directory -Filter 'Jeninnet.CQRS.Transport.*' |
        Sort-Object Name |
        ForEach-Object { $_.Name }
)
$knownPackages = @($expected + 'Jeninnet.CQRS.Idempotency.EntityFrameworkCore' + 'Jeninnet.CQRS.Mcp')
$rows = @{}
$inMatrix = $false

foreach($line in Get-Content -LiteralPath $DocsPath) {
    if($line -match '^##\s+Transport and store matrix') {
        $inMatrix = $true
        continue
    }

    if($inMatrix -and $line -match '^##\s+') {
        break
    }

    if(-not $inMatrix -or $line -notmatch '^\|') {
        continue
    }

    $cells = @($line.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim() })

    if($cells.Count -lt 5 -or $cells[0] -eq 'Transport' -or $cells[0] -match '^-+$') {
        continue
    }

    $transport = $cells[0]
    $package = $cells[1].Trim('`')
    $status = $cells[2]
    $evidence = $cells[3]
    $owner = $cells[4]

    if(-not $package.StartsWith('Jeninnet.CQRS', [StringComparison]::Ordinal)) {
        continue
    }

    if($rows.ContainsKey($package)) {
        throw "Duplicate AOT matrix row for package '$package'."
    }

    if($knownPackages -notcontains $package) {
        throw "Unknown AOT matrix package '$package'. Add the transport project or remove the row."
    }

    if($allowedStatuses -notcontains $status) {
        throw "Unsupported AOT status '$status' for '$package'. Use: $($allowedStatuses -join ', ')."
    }

    if([string]::IsNullOrWhiteSpace($evidence)) {
        throw "AOT matrix row '$package' has no evidence command."
    }

    if([string]::IsNullOrWhiteSpace($owner)) {
        throw "AOT matrix row '$package' has no owner."
    }

    $rows[$package] = [pscustomobject]@{
        Transport = $transport
        Package = $package
        Status = $status
        Evidence = $evidence
        Owner = $owner
    }
}

$failures = [System.Collections.Generic.List[string]]::new()

foreach($package in $expected) {
    if(-not $rows.ContainsKey($package)) {
        $failures.Add("Missing AOT matrix row for '$package'.")
    }
}

foreach($required in $RequireCertified) {
    $normalized = $required -replace '[\s\.-]', ''
    $match = $rows.Values | Where-Object {
        $packageName = $_.Package -replace '^Jeninnet\.CQRS(\.Transport)?\.?', ''
        ($_.Transport -replace '[\s\.-]', '') -eq $normalized -or
        $packageName -eq $normalized -or
        $_.Package -eq $required
    } | Select-Object -First 1

    if($null -eq $match) {
        $failures.Add("Required certified transport '$required' has no matrix row.")
    } elseif($match.Status -ne 'Certified') {
        $failures.Add("Transport '$required' must be Certified but is '$($match.Status)'.")
    }
}

if($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Error $_ }
    exit 1
}

$certified = @($rows.Values | Where-Object { $_.Status -eq 'Certified' }).Count
$trimClean = @($rows.Values | Where-Object { $_.Status -eq 'Trim-clean' }).Count
$exceptions = @($rows.Values | Where-Object { $_.Status -eq 'Documented exception' }).Count
$outside = @($rows.Values | Where-Object { $_.Status -eq 'Outside claim' }).Count

Write-Host "AOT transport matrix OK: $($rows.Count) owned rows ($certified certified, $trimClean trim-clean, $exceptions documented exceptions, $outside outside claim)."
exit 0
