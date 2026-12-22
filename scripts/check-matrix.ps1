param([string]$Directory = "$PSScriptRoot/../experiments/HTTP-RETRY-002/raw", [int]$Iterations = 5)
$ErrorActionPreference = 'Stop'
$total = 0
foreach ($i in 1..12) {
    $id = 'T{0:00}' -f $i
    $s = Get-Content -Raw -LiteralPath (Join-Path $Directory "$id.json") | ConvertFrom-Json
    if ($s.Scenario.Id -ne $id -or $s.Trials.Count -ne $Iterations -or !$s.Environment.ProcessPerTrial) { throw "$id metadata" }
    $index = 0
    foreach ($t in $s.Trials) {
        $index++
        $headers = @($t.Events | Where-Object Name -eq RequestHeadersStart)
        $starts = @($t.Events | Where-Object Name -eq RequestStart)
        $tcp = @($t.Connections.Id | Sort-Object -Unique)
        if ($t.Iteration -ne $index -or $t.SendAsync -ne 1 -or $t.RequestStart -ne 1 -or $starts.Count -ne 1 -or
            $t.Outcomes.Count -ne 1 -or $t.Outcomes[0].Error.Category -eq 'Canceled' -or
            $t.RequestHeadersStart -ne $headers.Count -or $headers.Count -lt 1 -or
            $t.Tcp -ne $tcp.Count -or $t.Tcp -ne $t.Connections.Count -or $t.Tcp -lt 1) { throw "$id/$index counters" }
        $complete = 0
        foreach ($c in $t.Connections) {
            if ($c.End -ne 'ShutdownSend' -or $c.StartedRequests -ne 1 -or $c.Requests.Count -ne 1) { throw "$id/$index connection" }
            $r = $c.Requests[0]
            $body = if ($s.Scenario.Content -eq 'Data') { 4 } else { 0 }
            $sent = switch ($s.Scenario.Fault) {
                Success200 { 61 }
                Status503 { 78 }
                CloseBeforeHeaders { 0 }
                CloseAfterHeaders { 57 }
                PartialHeaders { 28 }
                default { throw "$id unexpected fault" }
            }
            if ($r.Method -ne $s.Scenario.Method -or $null -ne $r.TransferEncoding -or [int]$r.ContentLength -ne $body -or
                $c.ReceivedBytes -ne ($r.HeaderBytes + $body) -or $c.SentBytes -ne $sent) { throw "$id/$index bytes" }
            $complete++
        }
        if ($t.Started -ne $complete -or $t.Complete -ne $complete) { throw "$id/$index parsing" }
        $total += $complete
    }
    Write-Output "$id checked $index trials"
}
Write-Output "Complete requests: $total"
