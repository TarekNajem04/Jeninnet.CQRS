#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$ToolsPath = (Join-Path $PSScriptRoot '../../docs/api-tools')
)

$ErrorActionPreference = 'Stop'

if(-not (Test-Path -LiteralPath $ToolsPath)) {
    throw "The generated API tools folder was not found: $ToolsPath"
}

# The netstandard2.0 metadata group also emits referenced core/contracts types.
# Those types already belong to the runtime API group; keeping both copies makes
# DocFX report duplicate UIDs. Keep only the analyzer and generator namespaces.
$keep = @(
    'Jeninnet.CQRS.Analyzers*',
    'Jeninnet.CQRS.Generators*'
)
$removed = 0

foreach($file in Get-ChildItem -LiteralPath $ToolsPath -Filter 'Jeninnet.CQRS.*.yml' -File) {
    $name = $file.Name
    $matched = $false
    foreach($pattern in $keep) {
        if($name -like $pattern) {
            $matched = $true
            break
        }
    }

    if(-not $matched) {
        Remove-Item -LiteralPath $file.FullName
        $removed++
    }
}

Write-Output "API tools cleanup OK: kept analyzer/generator metadata, removed $removed duplicate file(s)."
