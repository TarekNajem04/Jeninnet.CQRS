#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$DocsPath = (Join-Path $PSScriptRoot '../../docs')
)

$ErrorActionPreference = 'Stop'

# DocFX metadata does not remove files from a previous run. Leaving stale YAML
# behind duplicates UIDs or publishes deleted types, so start from a clean slate.
foreach($folder in @('api', 'api-tools')) {
    $path = Join-Path $DocsPath $folder
    if(Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}

Write-Output "API output reset OK: docs/api and docs/api-tools are empty."
