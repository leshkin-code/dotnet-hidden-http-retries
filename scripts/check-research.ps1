param([string]$Directory = "$PSScriptRoot/../experiments/HTTP-RETRY-003/raw", [int]$Iterations = 5)
$ErrorActionPreference = 'Stop'
$ids = @(
    1..14 | ForEach-Object { 'A{0:00}' -f $_ }
    1..9 | ForEach-Object { 'B{0:00}' -f $_ }
    1..4 | ForEach-Object { 'C{0:00}' -f $_ }
)
$headers = $tcp = $complete = $calls = $changes = $duplicates = 0
foreach ($id in $ids) {
    $s = Get-Content -Raw -LiteralPath (Join-Path $Directory "$id.json") | ConvertFrom-Json
    $case = $s.Scenario
    if ($case.Id -ne $id -or $s.Trials.Count -ne $Iterations -or !$s.Environment.ProcessPerTrial) { throw "$id metadata" }
    $index = 0
    foreach ($t in $s.Trials) {
        $index++
        $events = $t.Events.Name
        if ($t.Iteration -ne $index -or $t.SendAsync -ne 1 -or $t.RequestStart -ne 1 -or
            @($events -eq 'RequestStart').Count -ne 1 -or $t.Outcomes.Count -ne 1 -or
            $t.Outcomes[0].Error.Category -eq 'Canceled' -or
            $t.RequestHeadersStart -ne @($events -eq 'RequestHeadersStart').Count -or
            $t.RequestHeadersStart -ne @($events -eq 'RequestHeadersStop').Count -or
            $t.Tcp -ne $t.Connections.Count -or $t.Tcp -ne @($t.Connections.Id | Sort-Object -Unique).Count -or
            $t.Tcp -lt 1 -or $t.Tcp -ne $t.Complete -or $t.Started -ne $t.Complete) { throw "$id/$index counters" }
        $applied = $repeated = $sent = 0
        foreach ($c in $t.Connections) {
            $r = $c.Requests[0]
            if ($c.End -ne 'ShutdownSend' -or $c.StartedRequests -ne 1 -or $c.Requests.Count -ne 1 -or
                $r.Method -ne $case.Method -or $null -ne $r.TransferEncoding -or
                $c.ReceivedBytes -ne ($r.HeaderBytes + [int]$r.ContentLength) -or
                $c.SentBytes -ne [int]$case.Prefix) { throw "$id/$index framing" }
            $sent += $c.SentBytes
            if ($case.Fingerprint -and $c.NormalizedSha256 -notmatch '^[A-F0-9]{64}$') { throw "$id/$index digest" }
            if ($null -ne $case.Deduplicate) {
                if ($r.OperationId -ne 'synthetic-1' -or $c.Operation.OperationId -ne $r.OperationId -or
                    $c.Operation.Applied -ne !($case.Deduplicate -and $c.Operation.Duplicate)) { throw "$id/$index operation" }
                $applied += [int]$c.Operation.Applied
                $repeated += [int]$c.Operation.Duplicate
            }
        }
        if ($null -ne $case.Prefix -and (!$t.Reads.Count -or ($t.Reads | Measure-Object -Sum).Sum -ne $sent)) { throw "$id/$index inspect read/write difference" }
        if ($null -ne $case.Deduplicate -and ($t.Changes -ne $applied -or $t.Duplicates -ne $repeated -or $repeated -ne ($t.Complete - 1))) { throw "$id/$index effects" }
        $calls += $t.SendAsync
        $headers += $t.RequestHeadersStart
        $tcp += $t.Tcp
        $complete += $t.Complete
        $changes += $applied
        $duplicates += $repeated
    }
    $s.Trials | Group-Object -Property {
        "$($_.RequestHeadersStart)/$($_.Tcp)/$($_.Complete) CL=$($_.Connections[0].Requests[0].ContentLength) reads=$($_.Reads -join ',') changes=$($_.Changes) duplicates=$($_.Duplicates) $($_.Outcomes[0].Status)$($_.Outcomes[0].Error.Category)"
    } | ForEach-Object { "$id $($_.Count) x $($_.Name)" }
}
"calls=$calls headers=$headers tcp=$tcp complete=$complete changes=$changes duplicates=$duplicates"
