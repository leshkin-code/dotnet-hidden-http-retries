param([string]$Directory = "$PSScriptRoot/../experiments/HTTP-RETRY-004A/raw", [int]$Iterations = 5)
$ErrorActionPreference = 'Stop'
$sumHeaders = $sumComplete = $sumBytes = 0
$environment = $null
function Test-Clock($samples) {
    $previous = 0
    foreach ($sample in $samples) {
        if ($sample.Tick -le 0 -or $sample.Tick -lt $previous) { throw "$id/$index timestamp" }
        $previous = $sample.Tick
    }
}
foreach ($number in 1..19) {
    $id = 'E{0:00}' -f $number
    $s = Get-Content -Raw -LiteralPath (Join-Path $Directory "$id.json") | ConvertFrom-Json
    $p = $s.Scenario.Expect
    $meta = $s.Environment | ConvertTo-Json -Compress
    if (!$environment) { $environment = $meta }
    if ($environment -ne $meta -or !$s.Environment.ProcessPerTrial -or $s.Environment.StopwatchFrequency -le 0 -or
        $s.Scenario.Id -ne $id -or !$p -or $s.Trials.Count -ne $Iterations) { throw "$id metadata" }
    $index = 0
    foreach ($t in $s.Trials) {
        $index++
        foreach ($name in 'RequestStart','RequestHeadersStart','RequestHeadersStop','RequestContentStart','RequestContentStop','ResponseHeadersStart','ResponseHeadersStop') {
            if ($t.$name -ne @($t.Events.Name -eq $name).Count) { throw "$id/$index $name" }
        }
        if ($t.Iteration -ne $index -or $t.SendAsync -ne 1 -or $t.RequestStart -ne 1 -or $t.Outcomes.Count -ne 1 -or
            $t.Outcomes[0].Error.Category -eq 'Canceled' -or $t.Tcp -lt 1 -or $t.Tcp -ne $t.Connections.Count -or
            $t.Tcp -ne @($t.Connections.Id | Sort-Object -Unique).Count -or $t.Tcp -ne $t.HeaderBlocks -or
            $t.Started -ne $t.HeaderBlocks -or $t.RequestHeadersStart -ne $t.HeaderBlocks -or
            $t.RequestHeadersStop -ne $t.HeaderBlocks -or !$t.ReadSamples.Count -or
            ($t.Reads -join ',') -ne ($t.ReadSamples.Bytes -join ',')) { throw "$id/$index counters" }
        Test-Clock $t.ReadSamples
        if (@($t.Events | Where-Object Tick -le 0).Count) { throw "$id/$index event clock" }
        $bytes = $complete = $sent = 0
        foreach ($c in $t.Connections) {
            $x = $c.Exchange
            $h = $x.Headers
            Test-Clock $x.Stages
            $writes = @($x.Stages | Where-Object Name -in 'Interim','Final','Fragment','StatusLine')
            $full = [int]($x.BodyBytes -eq $p.Bytes)
            if ($c.End -ne 'ShutdownSend' -or $x.Stages[-1].Name -ne $c.End -or $c.StartedRequests -ne 1 -or
                $x.Stages[0].Name -ne 'RequestStart' -or $x.Stages[1].Name -ne 'HeadersComplete' -or
                $h.Method -ne 'POST' -or $null -eq $h.ContentLength -or $h.ContentLength -ne $p.Bytes -or
                $h.ExpectContinue -ne $p.Enabled -or $null -ne $h.TransferEncoding -or
                $c.ReceivedBytes -ne ($h.HeaderBytes + $x.BodyBytes) -or $x.BodyBytes -gt $p.Bytes -or
                $c.SentBytes -ne [int]($writes | Measure-Object Bytes -Sum).Sum -or
                $c.Requests.Count -ne $full -or @($x.Stages.Name -eq 'BodyComplete').Count -ne $full -or
                @($x.Stages.Name -eq 'BodyStart').Count -ne [int]($x.BodyBytes -gt 0)) { throw "$id/$index framing" }
            $bytes += $x.BodyBytes
            $complete += $full
            $sent += $c.SentBytes
        }
        if ($bytes -ne $t.BodyBytes -or $complete -ne $t.Complete -or ($t.Reads | Measure-Object -Sum).Sum -ne $sent) {
            throw "$id/$index inspect read/write or completion mismatch"
        }
        $sumHeaders += $t.HeaderBlocks
        $sumComplete += $complete
        $sumBytes += $bytes
    }
    $s.Trials | Group-Object -Property {
        "$($_.HeaderBlocks)/$($_.Complete) bytes=$($_.BodyBytes) content=$($_.RequestContentStart)/$($_.RequestContentStop) $($_.Outcomes[0].Status)$($_.Outcomes[0].Error.Category)"
    } | ForEach-Object { "$id $($_.Count) x $($_.Name)" }
}
"headers=$sumHeaders complete=$sumComplete bodyBytes=$sumBytes"
