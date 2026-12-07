#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$SitePath = (Join-Path $PSScriptRoot '../../docs/_site'),
    [string]$DocsPath = (Join-Path $PSScriptRoot '../../docs'),
    [switch]$CheckExternal,
    [int]$TimeoutSeconds = 20,
    [string[]]$ExternalAllowList = @()
)

$ErrorActionPreference = "Stop"

function Write-Failure {
    param([string]$Message)

    Write-Host "ERROR: $Message" -ForegroundColor Red
}

function Get-MarkdownLink {
    param([string]$Text)

    $links = [System.Collections.Generic.List[string]]::new()

    foreach($match in [regex]::Matches($Text, '\[[^\]]*\]\((?<url>[^)\s]+)(?:\s+"[^"]*")?\)')) {
        $links.Add($match.Groups['url'].Value.Trim())
    }

    foreach($match in [regex]::Matches($Text, '(?:href|src)="(?<url>[^"]+)"')) {
        $links.Add([System.Net.WebUtility]::HtmlDecode($match.Groups['url'].Value.Trim()))
    }

    return @($links)
}

function Get-SiteLinkAudit {
    param([string]$Root)

    $site = (Resolve-Path -LiteralPath $Root).Path
    $pages = @(Get-ChildItem -LiteralPath $site -Recurse -Filter '*.html' -File)
    $failures = [System.Collections.Generic.List[object]]::new()
    $external = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $internal = 0

    foreach($page in $pages) {
        $html = Get-Content -LiteralPath $page.FullName -Raw
        foreach($match in [regex]::Matches($html, '(?:href|src)="(?<url>[^"]+)"')) {
            $raw = [System.Net.WebUtility]::HtmlDecode($match.Groups['url'].Value.Trim())
            if([string]::IsNullOrWhiteSpace($raw) -or $raw.StartsWith('#')) {
                continue
            }

            $uri = $null
            if(-not [System.Uri]::TryCreate($raw, [System.UriKind]::RelativeOrAbsolute, [ref]$uri)) {
                $failures.Add([pscustomobject]@{ Page = $page.FullName; Url = $raw })
                continue
            }

            if($uri.IsAbsoluteUri) {
                if($uri.Scheme -eq 'http' -or $uri.Scheme -eq 'https') {
                    [void]$external.Add($uri.AbsoluteUri)
                }
                elseif($uri.Scheme -notin @('mailto', 'javascript', 'data', 'tel')) {
                    $failures.Add([pscustomobject]@{ Page = $page.FullName; Url = $raw })
                }

                continue
            }

            # Fragments and query strings are not part of the file path. Resolve only
            # the path portion so API member anchors and page anchors are checked
            # against the target file rather than treated as file names.
            $pathPart = ($raw -split '#', 2)[0]
            $pathPart = ($pathPart -split '\?', 2)[0]
            if([string]::IsNullOrWhiteSpace($pathPart)) {
                continue
            }

            $internal++
            $resolved = [System.Uri]::new([System.Uri]::new($page.FullName), $pathPart)
            $target = $resolved.LocalPath
            $candidates = [System.Collections.Generic.List[string]]::new()

            if([System.IO.Directory]::Exists($target)) {
                $candidates.Add((Join-Path $target 'index.html'))
                $candidates.Add((Join-Path $target 'toc.html'))
            }
            elseif([System.IO.File]::Exists($target)) {
                $candidates.Add($target)
            }
            elseif([string]::IsNullOrEmpty([System.IO.Path]::GetExtension($target))) {
                # DocFX normally writes .html, but tolerate extensionless links.
                $candidates.Add("$target.html")
                $candidates.Add((Join-Path $target 'index.html'))
                $candidates.Add((Join-Path $target 'toc.html'))
            }
            else {
                $candidates.Add($target)
            }

            if(-not ($candidates | Where-Object { [System.IO.File]::Exists($_) })) {
                $failures.Add([pscustomobject]@{ Page = $page.FullName; Url = $raw })
            }
        }
    }

    return [pscustomobject]@{
        Pages = $pages.Count
        InternalLinks = $internal
        ExternalUrls = @($external)
        Failures = @($failures)
    }
}

function Get-NavigationAudit {
    param([string]$Root)

    $docs = (Resolve-Path -LiteralPath $Root).Path
    $tocFiles = @(Get-ChildItem -LiteralPath $docs -Recurse -Filter 'toc.yml' -File | Where-Object {
        $_.FullName -notmatch '[\\/]api[\\/]' -and $_.FullName -notmatch '[\\/]_site[\\/]'
    })
    $entries = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

    foreach($toc in $tocFiles) {
        foreach($line in Get-Content -LiteralPath $toc.FullName) {
            $match = [regex]::Match($line, '^\s*-?\s*href:\s*(?<href>\S+)')
            if(-not $match.Success) {
                continue
            }

            $href = $match.Groups['href'].Value.Trim('"', "'")
            if($href -match '^https?://' -or $href -match '^#') {
                continue
            }

            $href = ($href -split '#')[0]
            if([string]::IsNullOrWhiteSpace($href)) {
                continue
            }

            $target = [System.IO.Path]::GetFullPath((Join-Path $toc.DirectoryName $href))
            if($target.EndsWith('.md', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $target)) {
                [void]$entries.Add($target)
            }
        }
    }

    $visited = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $queue = [System.Collections.Generic.Queue[string]]::new()
    foreach($entry in $entries) {
        $queue.Enqueue($entry)
    }

    while($queue.Count -gt 0) {
        $page = $queue.Dequeue()
        if(-not $visited.Add($page)) {
            continue
        }

        $text = Get-Content -LiteralPath $page -Raw
        foreach($link in Get-MarkdownLink -Text $text) {
            if($link -match '^(https?://|mailto:|#)' -or [string]::IsNullOrWhiteSpace($link)) {
                continue
            }

            $href = ($link -split '#')[0]
            if([string]::IsNullOrWhiteSpace($href)) {
                continue
            }

            $target = [System.IO.Path]::GetFullPath((Join-Path (Split-Path -Parent $page) $href))
            if(-not (Test-Path -LiteralPath $target) -and [string]::IsNullOrEmpty([System.IO.Path]::GetExtension($target))) {
                $target = "$target.md"
            }

            if($target.EndsWith('.md', [StringComparison]::OrdinalIgnoreCase) -and
                (Test-Path -LiteralPath $target) -and
                $target -notmatch '[\\/]api[\\/]' -and
                $target -notmatch '[\\/]_site[\\/]') {
                $queue.Enqueue($target)
            }
        }
    }

    $allPages = @(Get-ChildItem -LiteralPath $docs -Recurse -Filter '*.md' -File | Where-Object {
        $_.FullName -notmatch '[\\/]api[\\/]' -and $_.FullName -notmatch '[\\/]_site[\\/]'
    })
    $orphans = @($allPages | Where-Object { -not $visited.Contains($_.FullName) })

    return [pscustomobject]@{
        TocEntries = $entries.Count
        Pages = $allPages.Count
        Orphans = $orphans
    }
}

function Get-ApiLandingAudit {
    param([string]$Root)

    $apiLanding = Join-Path $Root 'api/toc.html'
    $packageRoot = Join-Path $Root 'packages'
    $failures = [System.Collections.Generic.List[string]]::new()

    if(-not (Test-Path -LiteralPath $apiLanding)) {
        $failures.Add("The API landing page is missing: api/toc.html")
    }

    if(-not (Test-Path -LiteralPath (Join-Path $Root 'api-tools/toc.html'))) {
        $failures.Add("The analyzer and generator API landing page is missing: api-tools/toc.html")
    }

    if(Test-Path -LiteralPath $packageRoot) {
        foreach($page in Get-ChildItem -LiteralPath $packageRoot -Filter '*.html' -File) {
            $html = Get-Content -LiteralPath $page.FullName -Raw
            if($html -notmatch 'href="[^"]*(?:api|api-tools)/[^"]+"') {
                $failures.Add("$($page.Name) has no API reference link.")
            }
        }
    }

    return @($failures)
}

function Test-ExternalLink {
    param(
        [string[]]$Urls,
        [int]$TimeoutSeconds,
        [string[]]$AllowList
    )

    $unique = @($Urls | Sort-Object -Unique)
    $results = $unique | ForEach-Object -Parallel {
        $url = $_
        $status = $null
        $errorMessage = $null

        # NuGet rate-limits bulk checks. Retry 429/503 with a short back-off and
        # keep the global concurrency low enough for the remaining hosts.
        for($attempt = 1; $attempt -le 3; $attempt++) {
            try {
                $response = Invoke-WebRequest `
                    -Uri $url `
                    -Method Get `
                    -MaximumRedirection 5 `
                    -TimeoutSec $using:TimeoutSeconds `
                    -UseBasicParsing `
                    -Headers @{ 'User-Agent' = 'Jeninnet.CQRS docs link checker' }

                $status = [int]$response.StatusCode
                $errorMessage = $null
                break
            }
            catch {
                $status = $_.Exception.Response.StatusCode.value__
                $errorMessage = $_.Exception.Message

                if($status -in @(429, 503) -and $attempt -lt 3) {
                    Start-Sleep -Seconds (2 * $attempt)
                    continue
                }

                break
            }
        }

        [pscustomobject]@{
            Url = $url
            Status = $status
            Error = $errorMessage
        }
    } -ThrottleLimit 4

    $failures = [System.Collections.Generic.List[object]]::new()
    foreach($result in $results) {
        if($result.Status -eq 200) {
            continue
        }

        $allowed = $false
        foreach($pattern in $AllowList) {
            if($result.Url -match $pattern) {
                $allowed = $true
                break
            }
        }

        if(-not $allowed) {
            $failures.Add($result)
        }
    }

    return [pscustomobject]@{
        Checked = $unique.Count
        Failures = @($failures)
    }
}

if(-not (Test-Path -LiteralPath $SitePath)) {
    throw "The built documentation site was not found: $SitePath. Run 'dotnet docfx build docs/docfx.json' first."
}

$siteResult = Get-SiteLinkAudit -Root $SitePath
$navigationResult = Get-NavigationAudit -Root $DocsPath
$apiFailures = Get-ApiLandingAudit -Root $SitePath

foreach($failure in $siteResult.Failures) {
    Write-Failure "Broken internal link on $($failure.Page): $($failure.Url)"
}

foreach($orphan in $navigationResult.Orphans) {
    Write-Failure "Unreachable documentation page: $($orphan.FullName)"
}

foreach($failure in $apiFailures) {
    Write-Failure $failure
}

$externalFailures = @()
if($CheckExternal) {
    $externalUrls = @(Get-ChildItem -LiteralPath (Join-Path $DocsPath 'packages') -Filter '*.md' -File | ForEach-Object {
        Get-MarkdownLink -Text (Get-Content -LiteralPath $_.FullName -Raw)
    })
    $externalUrls += Get-MarkdownLink -Text (Get-Content -LiteralPath (Join-Path $DocsPath '../README.md') -Raw)
    $externalUrls = @($externalUrls | Where-Object { $_ -match '^https?://' })

    $externalResult = Test-ExternalLink -Urls $externalUrls -TimeoutSeconds $TimeoutSeconds -AllowList $ExternalAllowList
    $externalFailures = @($externalResult.Failures)

    foreach($failure in $externalFailures) {
        Write-Failure "External link returned $($failure.Status) or failed: $($failure.Url) ($($failure.Error))"
    }
}
else {
    Write-Host "External link checks are opt-in; rerun with -CheckExternal before a release."
}

$failureCount = $siteResult.Failures.Count + $navigationResult.Orphans.Count + $apiFailures.Count + $externalFailures.Count
if($failureCount -gt 0) {
    Write-Host "$failureCount documentation link failure(s)." -ForegroundColor Red
    exit 1
}

Write-Host "Docs links OK: $($siteResult.Pages) site pages, $($siteResult.InternalLinks) internal links, $($navigationResult.Pages) source pages in $($navigationResult.TocEntries) TOC entries, API landing page present."
if($CheckExternal) {
    Write-Host "External links checked: $($externalResult.Checked)."
}
