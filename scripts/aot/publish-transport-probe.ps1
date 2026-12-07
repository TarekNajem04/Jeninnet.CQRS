#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [ValidateSet('INMEMORY', 'HTTP', 'RABBITMQ', 'KAFKA', 'AWS', 'AZURESERVICEBUS', 'GOOGLEPUBSUB', 'GRPC', 'MQTT', 'NATS', 'REDIS', 'SIGNALR')]
    [string]$Transport = 'HTTP',
    [switch]$Aot,
    [switch]$Run,
    [switch]$AllowWarnings,
    [string]$Runtime
)

$ErrorActionPreference = 'Stop'

if([string]::IsNullOrWhiteSpace($Runtime)) {
    $Runtime = if($env:OS -eq 'Windows_NT') { 'win-x64' } else { 'linux-x64' }
}

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $root 'samples/Jeninnet.CQRS.Sample.AotTransportProbe/Jeninnet.CQRS.Sample.AotTransportProbe.csproj'
$log = Join-Path ([System.IO.Path]::GetTempPath()) "jeninnet-aot-$Transport-$Runtime.log"

if(-not (Test-Path -LiteralPath $project)) {
    throw "AOT transport probe not found: $project"
}

$arguments = @(
    'publish', $project,
    '--configuration', 'Release',
    '--framework', 'net11.0',
    '--runtime', $Runtime,
    "-p:Transport=$Transport",
    '--nologo',
    '--verbosity', 'minimal'
)

if($Aot) {
    $arguments += '-p:AotPublish=true'
}

$output = & dotnet @arguments 2>&1
$exitCode = $LASTEXITCODE
$output | Set-Content -LiteralPath $log
$output | ForEach-Object { Write-Host $_ }

$trimWarnings = @($output | Select-String -Pattern '\bwarning IL\d{4}\b')
$trimErrors = @($output | Select-String -Pattern '\berror (IL|NETSDK|CS)\d+\b')

Write-Host "AOT probe: transport=$Transport runtime=$Runtime aot=$([bool]$Aot) warnings=$($trimWarnings.Count) errors=$($trimErrors.Count) log=$log"

if($exitCode -ne 0 -or $trimErrors.Count -gt 0) {
    exit 1
}

if($trimWarnings.Count -gt 0 -and -not $AllowWarnings) {
    Write-Error "Transport '$Transport' produced $($trimWarnings.Count) trim/AOT warning(s). Pass -AllowWarnings only for a documented matrix exception."
    exit 1
}

if($trimWarnings.Count -gt 0) {
    Write-Warning "Documented provider/core exception: $($trimWarnings.Count) trim/AOT warning(s). Keep the matrix row and owner current."
}

if($Run) {
    if(-not $Aot) {
        throw '-Run requires -Aot so the published binary is native.'
    }

    $publishDirectory = Join-Path $root "samples/Jeninnet.CQRS.Sample.AotTransportProbe/bin/Release/net11.0/$Runtime/publish"
    $executable = Join-Path $publishDirectory $(if($env:OS -eq 'Windows_NT') { 'Jeninnet.CQRS.Sample.AotTransportProbe.exe' } else { 'Jeninnet.CQRS.Sample.AotTransportProbe' })

    if(-not (Test-Path -LiteralPath $executable)) {
        throw "Published AOT probe not found: $executable"
    }

    & $executable
    exit $LASTEXITCODE
}

exit 0
