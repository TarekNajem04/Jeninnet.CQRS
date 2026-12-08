#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
#requires -Version 7
<#
.SYNOPSIS
  Certifies the netstandard2.0 and net462 consumer surface from packed NuGet artifacts.

.DESCRIPTION
  Packs Jeninnet.CQRS and Jeninnet.CQRS.Contracts into a temporary local feed, creates a
  netstandard2.0 class library and a net462 console consumer, restores them from that feed,
  builds both, and runs the net462 executable on Windows.

  The temp feed contains only this build's packages plus nuget.org. This is a package-install
  smoke, not a project-reference smoke.
#>

$ErrorActionPreference = 'Stop'

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$work = Join-Path ([System.IO.Path]::GetTempPath()) "jeninnet-legacy-$([Guid]::NewGuid().ToString('N'))"
$feed = Join-Path $work 'feed'
$buildProps = Get-Content -LiteralPath (Join-Path $repo 'Directory.Build.props') -Raw
$version = [regex]::Match($buildProps, '<Version>([^<]+)</Version>').Groups[1].Value.Trim()
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Directory.Build.props does not define a product Version.'
}

New-Item -ItemType Directory -Path $feed -Force | Out-Null

try {
    Write-Host "Packing legacy consumer feed into $feed"

    dotnet pack (Join-Path $repo 'src\Jeninnet.CQRS.Contracts\Jeninnet.CQRS.Contracts.csproj') `
        --configuration Release --output $feed --nologo /p:SolutionDir="$repo\" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Packing Jeninnet.CQRS.Contracts failed.' }

    dotnet pack (Join-Path $repo 'src\Jeninnet.CQRS\Jeninnet.CQRS.csproj') `
        --configuration Release --output $feed --nologo /p:SolutionDir="$repo\" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Packing Jeninnet.CQRS failed.' }

    $nugetConfig = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@
    Set-Content -Path (Join-Path $work 'NuGet.config') -Value $nugetConfig -Encoding utf8

    $netstandard = Join-Path $work 'netstandard2-consumer'
    New-Item -ItemType Directory -Path $netstandard -Force | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Jeninnet.CQRS" Version="$version" />
  </ItemGroup>
</Project>
"@ | Set-Content -Path (Join-Path $netstandard 'NetStandardConsumer.csproj') -Encoding utf8

    @"
using Jeninnet.CQRS.Interfaces;

namespace LegacyConsumer;

public sealed record LegacyCommand(string Value) : ICommand<string>;

public sealed class LegacyHandler : ICommandHandler<LegacyCommand, string> {
    public Task<string> HandleAsync(LegacyCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(command.Value);
}
"@ | Set-Content -Path (Join-Path $netstandard 'LegacyCommand.cs') -Encoding utf8

    @"
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit;
"@ | Set-Content -Path (Join-Path $netstandard 'IsExternalInit.cs') -Encoding utf8

    Write-Host 'Building netstandard2.0 consumer'
    dotnet build (Join-Path $netstandard 'NetStandardConsumer.csproj') --configuration Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'netstandard2.0 consumer build failed.' }

    if (-not $IsWindows) {
        Write-Host 'net462 consumer skipped: the .NET Framework runtime is only available on Windows.'
        return
    }

    $net462 = Join-Path $work 'net462-consumer'
    New-Item -ItemType Directory -Path $net462 -Force | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net462</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Jeninnet.CQRS" Version="$version" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="11.0.0" />
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net462" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
"@ | Set-Content -Path (Join-Path $net462 'Net462Consumer.csproj') -Encoding utf8

    @"
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit;
"@ | Set-Content -Path (Join-Path $net462 'IsExternalInit.cs') -Encoding utf8

    @'
using Jeninnet.CQRS;
using Jeninnet.CQRS.Interfaces;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddSingleton<ICqrsBroker, CqrsBroker>();
services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
services.AddTransient<ICommandHandler<LegacyCommand, string>, LegacyHandler>();

await using var provider = services.BuildServiceProvider();
var result = await provider.GetRequiredService<ICqrsBroker>()
    .DispatchAsync<LegacyCommand, string>(new LegacyCommand("net462"), default);

Console.WriteLine("net462 package dispatch: " + result);
return string.Equals(result, "net462", StringComparison.Ordinal) ? 0 : 1;

public sealed record LegacyCommand(string Value) : ICommand<string>;

public sealed class LegacyHandler : ICommandHandler<LegacyCommand, string> {
    public Task<string> HandleAsync(LegacyCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(command.Value);
}
'@ | Set-Content -Path (Join-Path $net462 'Program.cs') -Encoding utf8

    Write-Host 'Building net462 consumer'
    dotnet build (Join-Path $net462 'Net462Consumer.csproj') --configuration Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'net462 consumer build failed.' }

    $exe = Join-Path $net462 'bin\Release\net462\Net462Consumer.exe'
    Write-Host "Running $exe"
    & $exe | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'net462 consumer run failed.' }
}
finally {
    if (Test-Path $work) {
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}
