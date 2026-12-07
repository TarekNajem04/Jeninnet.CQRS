#
# Copyright (c) Jeninnet.
# Part of the Jeninnet Platform.
# Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
# Licensed under the MIT License.
#
param(
    [string]$MatrixPath,
    [string]$IndexPath,
    [string]$GapRegisterPath,
    [Alias('ExpectedRows')]
    [int]$ExpectedSameShapeRows = 92,
    [int]$ExpectedTransportRows = 19,
    [int]$ExpectedAdjacentRows = 30,
    [switch]$SelfTest
)

$ErrorActionPreference = "Stop"

# The authoritative matrix, gap register, and task ledger are maintainer-only
# files and are not part of the public snapshot. Pass their paths explicitly.
# The self-test builds its fixtures in a temporary folder.
if(-not $SelfTest) {
    if(-not $MatrixPath) {
        throw "Supply -MatrixPath with the local parity matrix to audit."
    }

    if(-not $IndexPath) {
        throw "Supply -IndexPath with the local task ledger to audit."
    }

    if(-not $GapRegisterPath) {
        throw "Supply -GapRegisterPath with the local gap register to audit."
    }
}

$script:StatusSymbols = @('●', '◐', '○', '—')
$script:AllowedDecisions = @(
    'SHIP',
    'NEXT',
    'TASK',
    'ADR-BOUNDARY',
    'RE-RUN',
    'FINISH',
    'EXTERNAL',
    'POST-1.0',
    'DONE / POST-1.0'
)
$script:OpenDecisions = @(
    'TASK',
    'NEXT',
    'ADR-BOUNDARY',
    'RE-RUN',
    'FINISH',
    'EXTERNAL',
    'POST-1.0'
)

function Split-TableRow {
    param([string]$Line)

    $trimmed = $Line.Trim()
    if(-not $trimmed.StartsWith('|')) {
        return $null
    }

    $trimmed = $trimmed.Substring(1)
    if($trimmed.EndsWith('|')) {
        $trimmed = $trimmed.Substring(0, $trimmed.Length - 1)
    }

    return @($trimmed -split '\|' | ForEach-Object { $_.Trim() })
}

function Test-TableSeparator {
    param([string[]]$Cells)

    if($null -eq $Cells -or $Cells.Count -eq 0) {
        return $false
    }

    foreach($cell in $Cells) {
        if($cell -notmatch '^:?-{3,}:?$') {
            return $false
        }
    }

    return $true
}

function Read-MarkdownTable {
    param(
        [string[]]$Lines,
        [int]$HeaderIndex
    )

    $headers = Split-TableRow -Line $Lines[$HeaderIndex]
    if($null -eq $headers) {
        throw "The table header at line $($HeaderIndex + 1) is invalid."
    }

    $rows = [System.Collections.Generic.List[object]]::new()
    $index = $HeaderIndex + 1

    if($index -lt $Lines.Count) {
        $separator = Split-TableRow -Line $Lines[$index]
        if(Test-TableSeparator -Cells $separator) {
            $index++
        }
    }

    while($index -lt $Lines.Count) {
        $line = $Lines[$index]
        if(-not $line.TrimStart().StartsWith('|')) {
            break
        }

        $cells = Split-TableRow -Line $line
        if($null -eq $cells -or (Test-TableSeparator -Cells $cells)) {
            $index++
            continue
        }

        if($cells.Count -ne $headers.Count) {
            throw "The table row at line $($index + 1) has $($cells.Count) cells; expected $($headers.Count)."
        }

        $values = [ordered]@{}
        for($column = 0; $column -lt $headers.Count; $column++) {
            $values[$headers[$column]] = $cells[$column]
        }

        $values['__line'] = $index + 1
        $rows.Add([pscustomobject]$values)
        $index++
    }

    return [pscustomobject]@{
        Headers = $headers
        Rows = @($rows)
    }
}

function Find-TableHeaderIndex {
    param(
        [string[]]$Lines,
        [string[]]$RequiredHeaders
    )

    for($index = 0; $index -lt $Lines.Count; $index++) {
        $cells = Split-TableRow -Line $Lines[$index]
        if($null -eq $cells) {
            continue
        }

        $missing = @($RequiredHeaders | Where-Object { $cells -notcontains $_ })
        if($missing.Count -eq 0) {
            return $index
        }
    }

    return -1
}

function Get-Cell {
    param(
        $Row,
        [string]$Name
    )

    return $Row.PSObject.Properties[$Name].Value
}

function Read-MatrixSection {
    param(
        [string]$Path,
        [int]$Section,
        [int]$ExpectedRows
    )

    if(-not (Test-Path -LiteralPath $Path)) {
        throw "Parity matrix not found: $Path"
    }

    $lines = @(Get-Content -LiteralPath $Path)
    $headingPattern = '^##\s+' + $Section + '\.'
    $headingIndex = -1

    for($index = 0; $index -lt $lines.Count; $index++) {
        if($lines[$index] -match $headingPattern) {
            $headingIndex = $index
            break
        }
    }

    if($headingIndex -lt 0) {
        throw "Matrix section $Section heading was not found in $Path."
    }

    $headerIndex = -1
    for($index = $headingIndex + 1; $index -lt $lines.Count; $index++) {
        if($lines[$index] -match '^##\s+') {
            break
        }

        $cells = Split-TableRow -Line $lines[$index]
        if($null -ne $cells -and $cells -contains '#' -and $cells -contains 'Jeninnet.CQRS') {
            $headerIndex = $index
            break
        }
    }

    if($headerIndex -lt 0) {
        throw "Matrix section $Section table header was not found in $Path."
    }

    $table = Read-MarkdownTable -Lines $lines -HeaderIndex $headerIndex
    $numberHeader = $table.Headers[0]
    $featureHeader = $table.Headers[1]
    $statusHeader = 'Jeninnet.CQRS'
    $rows = @{}

    foreach($row in $table.Rows) {
        $numberText = Get-Cell -Row $row -Name $numberHeader
        $number = 0
        if(-not [int]::TryParse($numberText, [ref]$number)) {
            throw "Matrix section $Section has a non-numeric row number '$numberText' at line $($row.__line)."
        }

        if($rows.ContainsKey($number)) {
            throw "Duplicate matrix row S${Section}:$number at line $($row.__line)."
        }

        $status = Get-Cell -Row $row -Name $statusHeader
        if($script:StatusSymbols -notcontains $status) {
            throw "Matrix row S${Section}:$number has unknown status '$status' at line $($row.__line)."
        }

        $rows[$number] = [pscustomobject]@{
            Section = $Section
            Number = $number
            Feature = Get-Cell -Row $row -Name $featureHeader
            Status = $status
            Line = $row.__line
        }
    }

    if($rows.Count -ne $ExpectedRows) {
        throw "Expected $ExpectedRows rows in matrix section $Section, found $($rows.Count)."
    }

    for($number = 1; $number -le $ExpectedRows; $number++) {
        if(-not $rows.ContainsKey($number)) {
            throw "Matrix section $Section is missing row $number."
        }
    }

    return $rows
}

function Get-NormalizedDecision {
    param([string]$Value)

    return ($Value -replace '\*', '').Trim()
}

function Get-TaskId {
    param([string]$Value)

    $match = [regex]::Match($Value, 'CQRS-\d+')
    if(-not $match.Success) {
        throw "The task cell '$Value' does not contain a CQRS task id."
    }

    return $match.Value
}

function Get-SummaryCount {
    param(
        [string]$Text,
        [string]$Label
    )

    $pattern = [regex]::Escape($Label) + ':\s*\*\*(?<count>\d+)\*\*'
    $match = [regex]::Match($Text, $pattern)
    if(-not $match.Success) {
        throw "The task ledger summary is missing '$Label'."
    }

    return [int]$match.Groups['count'].Value
}

function Read-TaskLedger {
    param([string]$Path)

    if(-not (Test-Path -LiteralPath $Path)) {
        throw "Task ledger not found: $Path"
    }

    $lines = @(Get-Content -LiteralPath $Path)
    $required = @('Task', 'Title', 'Group', 'Priority', 'Status', 'Decision', 'Matrix rows', 'Notes')
    $headerIndex = Find-TableHeaderIndex -Lines $lines -RequiredHeaders $required

    if($headerIndex -lt 0) {
        throw "The task ledger must contain the columns: $($required -join ', ')."
    }

    $headers = Split-TableRow -Line $lines[$headerIndex]
    $taskHeader = $headers[[Array]::IndexOf($headers, 'Task')]
    $titleHeader = $headers[[Array]::IndexOf($headers, 'Title')]
    $statusHeader = $headers[[Array]::IndexOf($headers, 'Status')]
    $decisionHeader = $headers[[Array]::IndexOf($headers, 'Decision')]
    $matrixHeader = $headers[[Array]::IndexOf($headers, 'Matrix rows')]
    $rows = [System.Collections.Generic.List[object]]::new()

    for($index = $headerIndex + 1; $index -lt $lines.Count; $index++) {
        if($lines[$index] -match '^##\s+') {
            break
        }

        $cells = Split-TableRow -Line $lines[$index]
        if($null -eq $cells -or (Test-TableSeparator -Cells $cells)) {
            continue
        }

        if($cells.Count -ne $headers.Count) {
            continue
        }

        $taskCell = $cells[[Array]::IndexOf($headers, $taskHeader)]
        if($taskCell -notmatch '`CQRS-\d+`') {
            continue
        }

        $values = [ordered]@{}
        for($column = 0; $column -lt $headers.Count; $column++) {
            $values[$headers[$column]] = $cells[$column]
        }

        $values['__line'] = $index + 1
        $row = [pscustomobject]$values
        $task = Get-TaskId -Value (Get-Cell -Row $row -Name $taskHeader)
        if(@($rows | Where-Object { $_.Task -eq $task }).Count -gt 0) {
            throw "Duplicate task ledger row for $task at line $($row.__line)."
        }

        $status = (Get-Cell -Row $row -Name $statusHeader).Trim()
        $statusClass = $null
        if($status -match '^(Done|DONE)\b') {
            $statusClass = 'Done'
        }
        elseif($status -match '^In progress\b') {
            $statusClass = 'In progress'
        }
        elseif($status -match '^CQRS side done;') {
            $statusClass = 'External'
        }
        elseif($status -match '^TODO\b') {
            $statusClass = 'TODO'
        }
        else {
            throw "Task $task has an unsupported status '$status' at line $($row.__line)."
        }

        $decision = Get-NormalizedDecision -Value (Get-Cell -Row $row -Name $decisionHeader)
        if($script:AllowedDecisions -notcontains $decision) {
            throw "Task $task has an unsupported decision '$decision' at line $($row.__line)."
        }

        $rows.Add([pscustomobject]@{
            Task = $task
            Title = (Get-Cell -Row $row -Name $titleHeader).Trim()
            Status = $status
            StatusClass = $statusClass
            Decision = $decision
            MatrixRows = (Get-Cell -Row $row -Name $matrixHeader).Trim()
            Line = $row.__line
        })
    }

    $text = $lines -join "`n"
    $declared = [pscustomobject]@{
        Total = Get-SummaryCount -Text $text -Label '- Total tasks'
        Done = Get-SummaryCount -Text $text -Label '- DONE'
        InProgress = Get-SummaryCount -Text $text -Label '- IN PROGRESS'
        External = Get-SummaryCount -Text $text -Label '- EXTERNAL / blocked'
        Todo = Get-SummaryCount -Text $text -Label '- TODO'
    }

    $decisionMatch = [regex]::Match($text, '\*\*Decision counts:\*\*\s*(?<line>[^\r\n]+)')
    if(-not $decisionMatch.Success) {
        throw "The task ledger summary is missing the decision counts."
    }

    $declaredDecisions = @{}
    foreach($token in ($decisionMatch.Groups['line'].Value.TrimEnd('.').Split('·'))) {
        $part = $token.Trim()
        if(-not $part) {
            continue
        }

        $match = [regex]::Match($part, '^(?<name>.+?)\s+(?<count>\d+)$')
        if(-not $match.Success) {
            throw "The decision count '$part' is invalid."
        }

        $declaredDecisions[$match.Groups['name'].Value.Trim()] = [int]$match.Groups['count'].Value
    }

    $actualDecisions = @{}
    foreach($row in $rows) {
        if(-not $actualDecisions.ContainsKey($row.Decision)) {
            $actualDecisions[$row.Decision] = 0
        }

        $actualDecisions[$row.Decision]++
    }

    return [pscustomobject]@{
        Tasks = @($rows)
        Declared = $declared
        Actual = [pscustomobject]@{
            Total = $rows.Count
            Done = @($rows | Where-Object { $_.StatusClass -eq 'Done' }).Count
            InProgress = @($rows | Where-Object { $_.StatusClass -eq 'In progress' }).Count
            External = @($rows | Where-Object { $_.StatusClass -eq 'External' }).Count
            Todo = @($rows | Where-Object { $_.StatusClass -eq 'TODO' }).Count
        }
        DeclaredDecisions = $declaredDecisions
        ActualDecisions = $actualDecisions
    }
}

function Read-GapRegister {
    param([string]$Path)

    if(-not (Test-Path -LiteralPath $Path)) {
        throw "Gap register not found: $Path"
    }

    $lines = @(Get-Content -LiteralPath $Path)
    $required = @('#', 'Capability / gap', 'Peer evidence', 'Disposition', 'Task', 'Status')
    $headerIndex = Find-TableHeaderIndex -Lines $lines -RequiredHeaders $required

    if($headerIndex -lt 0) {
        throw "The gap register must contain the columns: $($required -join ', ')."
    }

    $table = Read-MarkdownTable -Lines $lines -HeaderIndex $headerIndex
    $rows = [System.Collections.Generic.List[object]]::new()

    foreach($row in $table.Rows) {
        $taskCell = Get-Cell -Row $row -Name 'Task'
        if($taskCell -notmatch '`CQRS-\d+`') {
            continue
        }

        $task = Get-TaskId -Value $taskCell
        if(@($rows | Where-Object { $_.Task -eq $task }).Count -gt 0) {
            throw "Duplicate gap register row for $task at line $($row.__line)."
        }

        $status = (Get-Cell -Row $row -Name 'Status').Trim()
        if(@('DONE', 'TASK', 'ADR', 'POST-1.0', 'RE-RUN', 'EXTERNAL', 'FINISH', 'NEXT') -notcontains $status) {
            throw "Gap register task $task has an unsupported status '$status' at line $($row.__line)."
        }

        $rows.Add([pscustomobject]@{
            Task = $task
            Capability = (Get-Cell -Row $row -Name 'Capability / gap').Trim()
            Disposition = (Get-Cell -Row $row -Name 'Disposition').Trim()
            Status = $status
            Line = $row.__line
        })
    }

    return @($rows)
}

function Expand-MatrixCell {
    param([string]$Cell)

    $references = [System.Collections.Generic.List[object]]::new()
    $text = $Cell.Trim()

    if($text -match '^(—|-)\s*$' -or $text -match '^Process\b') {
        return @()
    }

    foreach($token in ($text -split '[,;]')) {
        $part = $token.Trim()
        if(-not $part) {
            continue
        }

        $section = 1
        $match = [regex]::Match($part, '^S(?<section>[1-3])\s*:\s*(?<rest>.+)$')
        if($match.Success) {
            $section = [int]$match.Groups['section'].Value
            $part = $match.Groups['rest'].Value.Trim()
        }

        $matched = $false
        foreach($range in [regex]::Matches($part, '(?<start>\d+)\s*[–—-]\s*(?<end>\d+)|(?<single>\d+)')) {
            $matched = $true
            if($range.Groups['single'].Success) {
                $start = [int]$range.Groups['single'].Value
                $end = $start
            }
            else {
                $start = [int]$range.Groups['start'].Value
                $end = [int]$range.Groups['end'].Value
            }

            for($number = [Math]::Min($start, $end); $number -le [Math]::Max($start, $end); $number++) {
                $references.Add([pscustomobject]@{
                    Section = $section
                    Number = $number
                })
            }
        }

        if(-not $matched) {
            throw "The matrix rows cell '$Cell' contains an unsupported reference '$part'."
        }
    }

    return @($references)
}

function Measure-ParityAudit {
    param(
        [string]$Matrix,
        [string]$Ledger,
        [string]$GapRegister,
        [int]$SameShapeRows,
        [int]$TransportRows,
        [int]$AdjacentRows
    )

    $sectionCounts = @{
        1 = $SameShapeRows
        2 = $TransportRows
        3 = $AdjacentRows
    }
    $matrixRows = @{}

    foreach($section in 1..3) {
        $rows = Read-MatrixSection -Path $Matrix -Section $section -ExpectedRows $sectionCounts[$section]
        foreach($row in $rows.Values) {
            $matrixRows["S${section}:$($row.Number)"] = $row
        }
    }

    $ledgerData = Read-TaskLedger -Path $Ledger
    $gaps = Read-GapRegister -Path $GapRegister
    $errors = [System.Collections.Generic.List[string]]::new()
    $invalidReferences = [System.Collections.Generic.List[string]]::new()
    $taskById = @{}

    foreach($task in $ledgerData.Tasks) {
        $taskById[$task.Task] = $task
    }

    $gapTaskIds = @{}
    foreach($gap in $gaps) {
        $gapTaskIds[$gap.Task] = $true
        if(-not $taskById.ContainsKey($gap.Task)) {
            $errors.Add("Gap register task $($gap.Task) is missing from the task ledger.")
            continue
        }

        $decision = $taskById[$gap.Task].Decision
        $matchesDecision = switch($gap.Status) {
            'DONE' { $decision -eq 'SHIP' -or $decision -eq 'DONE / POST-1.0' }
            'TASK' { $decision -eq 'TASK' -or $decision -eq 'NEXT' }
            'ADR' { $decision -eq 'ADR-BOUNDARY' }
            'NEXT' { $decision -eq 'NEXT' }
            'POST-1.0' { $decision -eq 'POST-1.0' -or $decision -eq 'DONE / POST-1.0' }
            default { $decision -eq $gap.Status }
        }

        if(-not $matchesDecision) {
            $errors.Add("Gap register task $($gap.Task) is '$($gap.Status)' but the ledger decision is '$decision'.")
        }
    }

    foreach($task in $ledgerData.Tasks) {
        if($script:OpenDecisions -contains $task.Decision -and -not $gapTaskIds.ContainsKey($task.Task)) {
            $errors.Add("Open task $($task.Task) is missing from the gap register.")
        }
    }

    foreach($name in @('Total', 'Done', 'InProgress', 'External', 'Todo')) {
        if($ledgerData.Declared.$name -ne $ledgerData.Actual.$name) {
            $errors.Add("Task ledger summary '$name' is $($ledgerData.Declared.$name) but the table has $($ledgerData.Actual.$name).")
        }
    }

    $decisions = @($ledgerData.DeclaredDecisions.Keys) + @($ledgerData.ActualDecisions.Keys) | Select-Object -Unique
    foreach($decision in $decisions) {
        $declared = if($ledgerData.DeclaredDecisions.ContainsKey($decision)) { $ledgerData.DeclaredDecisions[$decision] } else { 0 }
        $actual = if($ledgerData.ActualDecisions.ContainsKey($decision)) { $ledgerData.ActualDecisions[$decision] } else { 0 }
        if($declared -ne $actual) {
            $errors.Add("Decision count '$decision' is declared $declared but the table has $actual.")
        }
    }

    $coverage = @{}
    $processTasks = [System.Collections.Generic.List[object]]::new()
    foreach($task in $ledgerData.Tasks) {
        try {
            $references = Expand-MatrixCell -Cell $task.MatrixRows
        }
        catch {
            $errors.Add("$($task.Task): $($_.Exception.Message)")
            continue
        }

        if($references.Count -eq 0) {
            if($task.MatrixRows -notmatch '^(—|-)\s*$' -and $task.MatrixRows -notmatch '^Process\b') {
                $errors.Add("Task $($task.Task) has no matrix rows and is not marked as a process row.")
            }
            else {
                $processTasks.Add($task)
            }

            continue
        }

        foreach($reference in $references) {
            $key = "S$($reference.Section):$($reference.Number)"
            if($reference.Number -lt 1 -or $reference.Number -gt $sectionCounts[$reference.Section]) {
                $invalidReferences.Add("$($task.Task) references matrix row $key outside 1..$($sectionCounts[$reference.Section]).")
                continue
            }

            if(-not $coverage.ContainsKey($key)) {
                $coverage[$key] = [System.Collections.Generic.List[string]]::new()
            }

            $coverage[$key].Add($task.Task)
        }
    }

    foreach($key in $coverage.Keys) {
        $row = $matrixRows[$key]
        if(@('○', '—') -notcontains $row.Status) {
            continue
        }

        # A combined row may have a shipped half and an open half; only a row
        # whose entire owner set is done is a stale coverage claim.
        $owners = @($coverage[$key] | ForEach-Object { $taskById[$_] })
        if(@($owners | Where-Object { $_.StatusClass -ne 'Done' }).Count -eq 0) {
            $errors.Add("Unshipped matrix row $key ($($row.Status)) has only done owners: $($coverage[$key] -join ', ').")
        }

        if($row.Status -eq '—') {
            $boundaryOwners = @($owners | Where-Object { @('ADR-BOUNDARY', 'POST-1.0', 'EXTERNAL', 'RE-RUN') -contains $_.Decision })
            if($boundaryOwners.Count -eq 0) {
                $errors.Add("Boundary row $key has no ADR, post-1.0, external, or re-run owner.")
            }
        }
    }

    $shipped = 0
    $tracked = [System.Collections.Generic.List[object]]::new()
    $uncovered = [System.Collections.Generic.List[object]]::new()
    foreach($row in $matrixRows.Values) {
        if($row.Status -eq '●') {
            $shipped++
            continue
        }

        $key = "S$($row.Section):$($row.Number)"
        if($coverage.ContainsKey($key)) {
            $tracked.Add([pscustomobject]@{
                Row = $row
                Tasks = @($coverage[$key])
            })
        }
        else {
            $uncovered.Add($row)
        }
    }

    $sameShape = @($matrixRows.Values | Where-Object { $_.Section -eq 1 })
    $score = 0.0
    foreach($row in $sameShape) {
        if($row.Status -eq '●') {
            $score += 1
        }
        elseif($row.Status -eq '◐') {
            $score += 0.5
        }
    }

    $matrixText = @(Get-Content -LiteralPath $Matrix) -join "`n"
    $supportMatch = [regex]::Match(
        $matrixText,
        '\|\s*Jeninnet\.CQRS\s*\|\s*(?<supported>\d+(?:\.\d+)?)\s*/\s*(?<total>\d+)\s*\|\s*(?<percent>\d+(?:\.\d+)?)%\s*\|')

    if(-not $supportMatch.Success) {
        $errors.Add("The support-share table is missing the Jeninnet.CQRS row.")
    }
    else {
        $supported = [double]$supportMatch.Groups['supported'].Value
        $total = [int]$supportMatch.Groups['total'].Value
        $percent = [double]$supportMatch.Groups['percent'].Value
        $computedPercent = [Math]::Round($score / $SameShapeRows * 100, 1)

        if([Math]::Abs($supported - $score) -gt 0.01) {
            $errors.Add("The support-share table says $supported/$total but the matrix scores $score/$SameShapeRows.")
        }

        if($total -ne $SameShapeRows) {
            $errors.Add("The support-share table totals $total rows; expected $SameShapeRows.")
        }

        if([Math]::Abs($percent - $computedPercent) -gt 0.05) {
            $errors.Add("The support-share table says $percent% but the matrix scores $computedPercent%.")
        }
    }

    return [pscustomobject]@{
        Total = $matrixRows.Count
        SectionCounts = $sectionCounts
        Shipped = $shipped
        Tracked = @($tracked | Sort-Object { $_.Row.Section }, { $_.Row.Number })
        Uncovered = @($uncovered | Sort-Object Section, Number)
        ProcessTasks = @($processTasks)
        InvalidReferences = $invalidReferences
        Errors = $errors
        Score = $score
    }
}

function Write-AuditResult {
    param($Result)

    Write-Host "Parity matrix: $($Result.Total) rows (same-shape $($Result.SectionCounts[1]), transport $($Result.SectionCounts[2]), adjacent $($Result.SectionCounts[3]))"
    Write-Host "Shipped (●): $($Result.Shipped)"
    Write-Host "Tracked gaps (non-● with owner): $($Result.Tracked.Count)"

    foreach($tracked in $Result.Tracked) {
        Write-Host "  row S$($tracked.Row.Section):$($tracked.Row.Number): $($tracked.Tasks -join ', ') — $($tracked.Row.Feature)"
    }

    Write-Host "Process tasks: $($Result.ProcessTasks.Count)"
    foreach($task in $Result.ProcessTasks) {
        Write-Host "  $($task.Task): $($task.Title)"
    }

    if($Result.InvalidReferences.Count -gt 0) {
        $Result.InvalidReferences | ForEach-Object { Write-Host "INVALID: $_" -ForegroundColor Red }
        Write-Host "$($Result.InvalidReferences.Count) invalid task reference(s)." -ForegroundColor Red
        exit 1
    }

    if($Result.Errors.Count -gt 0) {
        $Result.Errors | ForEach-Object { Write-Host "ERROR: $_" -ForegroundColor Red }
        Write-Host "$($Result.Errors.Count) ledger error(s)." -ForegroundColor Red
        exit 1
    }

    if($Result.Uncovered.Count -gt 0) {
        $Result.Uncovered | ForEach-Object {
            Write-Host "UNCOVERED row S$($_.Section):$($_.Number): $($_.Feature) (line $($_.Line))" -ForegroundColor Red
        }

        Write-Host "$($Result.Uncovered.Count) uncovered rows" -ForegroundColor Red
        exit 1
    }

    Write-Host "Uncovered rows: 0"
    Write-Host "0 uncovered rows" -ForegroundColor Green
}

function Write-FixtureFile {
    param(
        [string]$Path,
        [string]$Content
    )

    Set-Content -LiteralPath $Path -Value $Content -Encoding utf8
}

function Invoke-FixtureProcess {
    param(
        [string]$Matrix,
        [string]$Ledger,
        [string]$Gaps
    )

    $arguments = @(
        '-NoProfile',
        '-File', $PSCommandPath,
        '-MatrixPath', $Matrix,
        '-IndexPath', $Ledger,
        '-GapRegisterPath', $Gaps,
        '-ExpectedSameShapeRows', '2',
        '-ExpectedTransportRows', '2',
        '-ExpectedAdjacentRows', '2'
    )

    $output = & pwsh @arguments 2>&1 | Out-String
    return [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Output = $output
    }
}

function Invoke-SelfTest {
    $temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("jeninnet-parity-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $temporaryRoot | Out-Null

    try {
        $matrix = @'
## 1. Fixture same-shape
| # | Feature | Jeninnet.CQRS | A |
|---|---|---|---|
| 1 | Shipped | ● | ● |
| 2 | Gap | ◐ | ● |

## 2. Fixture transport
| # | Transport | Jeninnet.CQRS | A |
|---|---|---|---|
| 1 | Shipped | ● | ● |
| 2 | Gap | ○ | ● |

## 3. Fixture adjacent
| # | Capability | Jeninnet.CQRS | A |
|---|---|---|---|
| 1 | Shipped | ● | ● |
| 2 | Gap | ○ | ● |

## 4. Support share
| Library | Supported rows | Share of same-shape rows |
|---|---|---|
| Jeninnet.CQRS | 1.5/2 | 75.0% |
'@

        $ledger = @'
## Summary

- Total tasks: **2**
- DONE: **1**
- IN PROGRESS: **0**
- EXTERNAL / blocked: **0**
- TODO: **1**

**Decision counts:** SHIP 1 · TASK 1.

## Task table

| Task | Title | Group | Priority | Status | Decision | Matrix rows | Notes |
|---|---|---|---|---|---|---|---|
| `CQRS-100` | Fixture shipped | `07-Quality` | P1 | DONE | **SHIP** | S1:1, S2:1, S3:1 | Fixture. |
| `CQRS-101` | Fixture gap | `07-Quality` | P2 | TODO | **TASK** | S1:2, S2:2, S3:2 | Fixture. |
'@

        $gaps = @'
| # | Capability / gap | Peer evidence | Disposition | Task | Status |
|---|---|---|---|---|---|
| 1 | Fixture shipped | peer | Implementation | `CQRS-100` | DONE |
| 2 | Fixture gap | peer | Implementation | `CQRS-101` | TASK |
'@

        $validMatrix = Join-Path $temporaryRoot 'valid-matrix.md'
        $validLedger = Join-Path $temporaryRoot 'valid-ledger.md'
        $validGaps = Join-Path $temporaryRoot 'valid-gaps.md'
        Write-FixtureFile -Path $validMatrix -Content $matrix
        Write-FixtureFile -Path $validLedger -Content $ledger
        Write-FixtureFile -Path $validGaps -Content $gaps

        $result = Measure-ParityAudit -Matrix $validMatrix -Ledger $validLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if($result.Uncovered.Count -ne 0 -or $result.Shipped -ne 3 -or $result.Tracked.Count -ne 3) {
            throw "Self-test failed: a fully covered fixture must have 3 shipped rows, 3 tracked rows, and 0 uncovered rows."
        }

        $validProcess = Invoke-FixtureProcess -Matrix $validMatrix -Ledger $validLedger -Gaps $validGaps
        if($validProcess.ExitCode -ne 0 -or $validProcess.Output -notmatch '0 uncovered rows') {
            throw "Self-test failed: the valid fixture must exit 0 and print '0 uncovered rows'. Output: $($validProcess.Output)"
        }

        $uncoveredMatrix = Join-Path $temporaryRoot 'uncovered-matrix.md'
        $uncoveredLedger = Join-Path $temporaryRoot 'uncovered-ledger.md'
        $uncoveredGaps = Join-Path $temporaryRoot 'uncovered-gaps.md'
        Write-FixtureFile -Path $uncoveredMatrix -Content $matrix
        Write-FixtureFile -Path $uncoveredLedger -Content ($ledger.Replace('S1:2, S2:2, S3:2', 'S1:2, S2:2'))
        Write-FixtureFile -Path $uncoveredGaps -Content $gaps

        $result = Measure-ParityAudit -Matrix $uncoveredMatrix -Ledger $uncoveredLedger -GapRegister $uncoveredGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if($result.Uncovered.Count -ne 1 -or $result.Uncovered[0].Section -ne 3 -or $result.Uncovered[0].Number -ne 2) {
            throw "Self-test failed: an untracked non-● row must be reported as uncovered."
        }

        $uncoveredProcess = Invoke-FixtureProcess -Matrix $uncoveredMatrix -Ledger $uncoveredLedger -Gaps $uncoveredGaps
        if($uncoveredProcess.ExitCode -ne 1 -or $uncoveredProcess.Output -notmatch 'UNCOVERED') {
            throw "Self-test failed: the uncovered fixture must exit 1 and print UNCOVERED. Output: $($uncoveredProcess.Output)"
        }

        $invalidLedger = Join-Path $temporaryRoot 'invalid-ledger.md'
        Write-FixtureFile -Path $invalidLedger -Content ($ledger.Replace('S2:2', 'S2:9'))
        $result = Measure-ParityAudit -Matrix $validMatrix -Ledger $invalidLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if($result.InvalidReferences.Count -ne 1 -or $result.InvalidReferences[0] -notmatch 'S2:9') {
            throw "Self-test failed: an out-of-range matrix reference must be invalid."
        }

        $badCountLedger = Join-Path $temporaryRoot 'bad-count-ledger.md'
        Write-FixtureFile -Path $badCountLedger -Content ($ledger.Replace('- DONE: **1**', '- DONE: **0**'))
        $result = Measure-ParityAudit -Matrix $validMatrix -Ledger $badCountLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if($result.Errors.Count -eq 0) {
            throw "Self-test failed: a summary count mismatch must be reported."
        }

        $badShareMatrix = Join-Path $temporaryRoot 'bad-share-matrix.md'
        Write-FixtureFile -Path $badShareMatrix -Content ($matrix.Replace('1.5/2 | 75.0%', '1.5/2 | 50.0%'))
        $result = Measure-ParityAudit -Matrix $badShareMatrix -Ledger $validLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if($result.Errors.Count -eq 0) {
            throw "Self-test failed: a stale support-share percentage must be reported."
        }

        $boundaryMatrix = Join-Path $temporaryRoot 'boundary-matrix.md'
        Write-FixtureFile -Path $boundaryMatrix -Content ($matrix.Replace('| 2 | Gap | ○ | ● |', '| 2 | Gap | — | ● |'))
        $result = Measure-ParityAudit -Matrix $boundaryMatrix -Ledger $validLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2
        if(@($result.Errors | Where-Object { $_ -match 'Boundary row' }).Count -ne 2) {
            throw "Self-test failed: boundary rows must be owned by an ADR, post-1.0, external, or re-run task."
        }

        $missingColumnLedger = Join-Path $temporaryRoot 'missing-column-ledger.md'
        Write-FixtureFile -Path $missingColumnLedger -Content ($ledger.Replace('| Task | Title | Group | Priority | Status | Decision | Matrix rows | Notes |', '| Task | Title | Group | Priority | Status | Decision | Notes |'))
        $thrown = $null
        try {
            Measure-ParityAudit -Matrix $validMatrix -Ledger $missingColumnLedger -GapRegister $validGaps -SameShapeRows 2 -TransportRows 2 -AdjacentRows 2 | Out-Null
        }
        catch {
            $thrown = $_
        }

        if($null -eq $thrown -or $thrown.Exception.Message -notmatch 'Matrix rows') {
            throw "Self-test failed: the checker must reject a ledger without a Matrix rows column."
        }

        Write-Host "Parity checker self-test passed: sections, coverage, invalid references, boundary rows, ledger counts, support share, and process exit codes." -ForegroundColor Green
    }
    finally {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if($SelfTest) {
    Invoke-SelfTest
    exit 0
}

$result = Measure-ParityAudit `
    -Matrix $MatrixPath `
    -Ledger $IndexPath `
    -GapRegister $GapRegisterPath `
    -SameShapeRows $ExpectedSameShapeRows `
    -TransportRows $ExpectedTransportRows `
    -AdjacentRows $ExpectedAdjacentRows

Write-AuditResult -Result $result
