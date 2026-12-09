#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$Configuration = 'Release',
    [string]$OutputPath = (Join-Path $env:TEMP 'jeninnet-analyzer-packages')
)

$ErrorActionPreference = 'Stop'

# These projects set IncludeBuildOutput=false and must place their assemblies
# under analyzers/dotnet/cs, otherwise consumers receive an empty package.
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$solutionDirectory = $root.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
$projects = @(
    @{
        Name = 'Jeninnet.CQRS.Generators'
        Path = Join-Path $root 'src/Jeninnet.CQRS.Generators/Jeninnet.CQRS.Generators.csproj'
    },
    @{
        Name = 'Jeninnet.CQRS.Analyzers'
        Path = Join-Path $root 'src/Jeninnet.CQRS.Analyzers/Jeninnet.CQRS.Analyzers.csproj'
    }
)

New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null

foreach($project in $projects) {
    if(-not (Test-Path -LiteralPath $project.Path)) {
        throw "Analyzer project not found: $($project.Path)"
    }

    # dotnet pack no longer produces the assembly itself for these projects; build first so
    # $(TargetPath) exists when the pack target adds it under analyzers/dotnet/cs.
    & dotnet build $project.Path `
        --configuration $Configuration `
        --nologo `
        --verbosity minimal `
        "-p:SolutionDir=$solutionDirectory"

    if($LASTEXITCODE -ne 0) {
        throw "dotnet build failed for $($project.Name)."
    }

    & dotnet pack $project.Path `
        --configuration $Configuration `
        --no-build `
        --nologo `
        --verbosity minimal `
        --output $OutputPath `
        "-p:SolutionDir=$solutionDirectory"

    if($LASTEXITCODE -ne 0) {
        throw "dotnet pack failed for $($project.Name)."
    }

    $package = Get-ChildItem -LiteralPath $OutputPath -Filter "$($project.Name).*.nupkg" -File |
        Sort-Object LastWriteTimeUtc |
        Select-Object -Last 1

    if($null -eq $package) {
        throw "No package was produced for $($project.Name)."
    }

    $archive = [System.IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $analyzers = @($archive.Entries | Where-Object {
            $_.FullName -match '^analyzers/dotnet/cs/.+\.dll$'
        })

        if($analyzers.Count -eq 0) {
            throw "$($package.Name) does not contain an analyzers/dotnet/cs assembly."
        }

        Write-Output "$($package.Name): $($analyzers.Count) analyzer assembly(ies)."
    }
    finally {
        $archive.Dispose()
    }
}

Write-Output "Analyzer packaging OK: $($projects.Count) packages contain analyzers/dotnet/cs."
