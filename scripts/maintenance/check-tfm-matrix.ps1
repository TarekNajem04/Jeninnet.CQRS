#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$expected = @{
  'Jeninnet.CQRS' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Analyzers' = 'netstandard2.0'
  'Jeninnet.CQRS.AspNetCore' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Caching' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.ClaimCheck.AmazonS3' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.ClaimCheck.AzureBlob' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.ClaimCheck.FileSystem' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Cli' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Contracts' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Diagnostics' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Encryption' = 'net10.0;net11.0'
  'Jeninnet.CQRS.FluentValidation' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Generators' = 'netstandard2.0'
  'Jeninnet.CQRS.HealthChecks' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Idempotency' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Mcp' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Idempotency.EntityFrameworkCore' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Resilience' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Results.CSharpFunctionalExtensions' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Results.ErrorOr' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Results.FluentResults' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Sagas' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Sagas.EntityFrameworkCore' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Serialization.MessagePack' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Serialization.NewtonsoftJson' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Testing' = 'net462;netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Aws' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.AzureServiceBus' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.AzureStorageQueues' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.GooglePubSub' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Grpc' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Http' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Kafka' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Mqtt' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Nats' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.PostgreSql' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Transport.RabbitMq' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.Redis' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Transport.SignalR' = 'net10.0;net11.0'
  'Jeninnet.CQRS.Transport.SqlServer' = 'netstandard2.0;net10.0;net11.0'
  'Jeninnet.CQRS.Validation' = 'net10.0;net11.0'
}
$buildPropsPath = Join-Path $root 'Directory.Build.props'
$buildPropsText = Get-Content $buildPropsPath -Raw
if ($buildPropsText -notmatch '<RuntimeTargetFrameworks>([^<]+)</RuntimeTargetFrameworks>') {
  Write-Error "Directory.Build.props must define RuntimeTargetFrameworks."
  exit 1
}
$runtimeTargetFrameworks = $Matches[1].Trim()
if ($buildPropsText -notmatch [regex]::Escape('<TargetFrameworks>$(RuntimeTargetFrameworks)</TargetFrameworks>')) {
  Write-Error 'The global TargetFrameworks default must use $(RuntimeTargetFrameworks).'
  exit 1
}

$fail = @()
$seen = @()
foreach ($dir in Get-ChildItem (Join-Path $root 'src') -Directory | Sort-Object Name) {
  $csproj = Join-Path $dir.FullName ($dir.Name + '.csproj')
  if (-not (Test-Path $csproj)) { continue }
  $text = Get-Content $csproj -Raw
  if ($text -match '<IsPackable>\s*false\s*</IsPackable>') { continue }
  $name = $dir.Name
  $seen += $name
  if ($text -match [regex]::Escape("<TargetFrameworks>$runtimeTargetFrameworks</TargetFrameworks>")) {
    $fail += "Project $name hardcodes the standard runtime set; use the RuntimeTargetFrameworks property."
  }
  $tfms = ((dotnet msbuild $csproj -getProperty:TargetFrameworks -nologo 2>$null) | Out-String).Trim()
  $tfm = ((dotnet msbuild $csproj -getProperty:TargetFramework -nologo 2>$null) | Out-String).Trim()
  $actual = if ($tfms) { $tfms } else { $tfm }
  if (-not $expected.ContainsKey($name)) { $fail += "Unexpected packable project (add to matrix): $name => $actual"; continue }
  if ($actual -ne $expected[$name]) { $fail += "TFM mismatch for ${name}: expected '$($expected[$name])' actual '$actual'" }
}
foreach ($k in $expected.Keys) { if ($seen -notcontains $k) { $fail += "Expected project missing: $k" } }
if ($fail.Count -gt 0) { $fail | ForEach-Object { Write-Error $_ }; exit 1 }
Write-Output "TFM matrix OK: $($seen.Count) packable projects."
