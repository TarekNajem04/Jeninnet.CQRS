#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fail = @()

function Get-Version([string]$path) {
    $text = Get-Content $path -Raw
    $m = [regex]::Match($text, 'public const int CurrentVersion\s*=\s*(?<v>\d+)\s*;')
    if (-not $m.Success) { throw "Could not read CurrentVersion from $path" }
    return [int]$m.Groups['v'].Value
}

$components = @(
    @{
        Name = 'Idempotency.EntityFrameworkCore'
        SchemaDir = Join-Path $root 'src/Jeninnet.CQRS.Idempotency.EntityFrameworkCore/Schema'
        VersionFile = Join-Path $root 'src/Jeninnet.CQRS.Idempotency.EntityFrameworkCore/DurabilitySchema.cs'
        Context = Join-Path $root 'src/Jeninnet.CQRS.Idempotency.EntityFrameworkCore/IdempotencyDbContext.cs'
    },
    @{
        Name = 'Sagas.EntityFrameworkCore'
        SchemaDir = Join-Path $root 'src/Jeninnet.CQRS.Sagas.EntityFrameworkCore/Schema'
        VersionFile = Join-Path $root 'src/Jeninnet.CQRS.Sagas.EntityFrameworkCore/DurabilitySchema.cs'
        Context = Join-Path $root 'src/Jeninnet.CQRS.Sagas.EntityFrameworkCore/SagaDbContext.cs'
    }
)

foreach ($c in $components) {
    $version = Get-Version $c.VersionFile
    if ($version -lt 1) { $fail += "$($c.Name): CurrentVersion must be >= 1." }

    if (-not (Test-Path $c.SchemaDir)) { $fail += "$($c.Name): missing Schema directory."; continue }
    $scripts = Get-ChildItem $c.SchemaDir -Filter '*.sql' | Sort-Object Name
    if ($scripts.Count -eq 0) { $fail += "$($c.Name): no SQL scripts found." }

    $baseline = $scripts | Where-Object { $_.Name -match ('^0*' + $version + '\.baseline(\..+)?\.sql$') }
    if (-not $baseline) { $fail += "$($c.Name): missing baseline script for version $version (expected ####.baseline.sql)." }

    foreach ($s in $scripts) {
        $name = $s.Name
        if ($name -notmatch '^\d{4}\.(baseline|upgrade)(\..+)?\.sql$') {
            $fail += "$($c.Name): script name '$name' must match ####.baseline.sql or ####.upgrade.*.sql."
        }
        $sql = Get-Content $s.FullName -Raw
        # Baseline scripts must stamp the schema version table; upgrade scripts are applied by the
        # schema manager which stamps the version after successful execution.
        if ($name -match '\.baseline(\.|$)' -and $sql -notmatch '__CqrsSchemaVersions') {
            $fail += "$($c.Name): baseline script '$name' does not reference __CqrsSchemaVersions."
        }
        if ($name -match '\.upgrade\.' -and $sql -notmatch '(?i)(create|alter|insert|update|drop)') {
            $fail += "$($c.Name): upgrade script '$name' does not appear to contain schema changes."
        }
    }

    $ctx = Get-Content $c.Context -Raw
    if ($ctx -notmatch 'DbSet<SchemaVersionRecord>\s+SchemaVersions') { $fail += "$($c.Name): DbContext missing SchemaVersions DbSet." }
    if ($ctx -notmatch 'ToTable\(DurabilitySchema\.TableName\)') { $fail += "$($c.Name): DbContext missing schema version table mapping." }
}

if ($fail.Count -gt 0) {
    Write-Error ("Schema migration gate failed:`n - " + ($fail -join "`n - "))
    exit 1
}

Write-Host "Schema migration gate passed ($($components.Count) durable EF packages)." -ForegroundColor Green
