param(
    [string]$Directory = "$PSScriptRoot/../experiments/HTTP-RETRY-004B/raw",
    [int]$Iterations = 5,
    [switch]$Abortive,
    [string]$Case
)
$ErrorActionPreference = 'Stop'
$ids = if ($Case) {
    if ($Case -notmatch '^X?[NPD][0-9]{2}$') { throw 'Invalid case' }
    @($Case)
} elseif ($Abortive) {
    'XN03','XN05','XN07','XN09','XN11','XP03','XP05','XP07','XD03'
} else {
    'N01','N02','N03','N04','N05','N06','N07','N08','N09','N10','N11','P01','P02','P03','P04','P05','P06','P07','P08','P09','P10','P11','P12','D01','D02','D03'
}
$trials = $calls = $tcp = $blocks = $full = $warm = $attempts = 0
$meta = $null
foreach ($id in $ids) {
    $s = Get-Content -Raw -LiteralPath (Join-Path $Directory "$id.json") | ConvertFrom-Json
    $environment = $s.Environment | ConvertTo-Json -Compress
    if (!$meta) { $meta = $environment }
    if ($meta -ne $environment -or $s.Scenario.Id -ne $id -or $s.Trials.Count -ne $Iterations -or
        !$s.Environment.ProcessPerTrial -or $s.Environment.Configuration -ne 'Release') { throw "$id metadata" }
    $index = 0
    $summary = foreach ($t in $s.Trials) {
        $index++
        $w = $t.Session.Calls
        $label = "$id/$index"
        if ($t.Iteration -ne $index -or $t.SendAsync -ne $s.Scenario.Calls -or $t.SendAsync -ne $w.Count -or
            $w[-1].CallId -ne 'measured' -or $t.Outcomes.Count -ne $w.Count -or
            $t.Session.Frequency -ne $s.Environment.StopwatchFrequency -or $t.Tcp -lt 1 -or
            $t.Tcp -ne $t.Connections.Count -or @($t.Connections.Id | Sort-Object -Unique).Count -ne $t.Tcp) { throw "$label calls" }
        foreach ($name in 'RequestStart','RequestHeadersStart','RequestHeadersStop','RequestContentStart','RequestContentStop','ResponseHeadersStart','ResponseHeadersStop') {
            if ($t.$name -ne @($t.Events.Name -eq $name).Count) { throw "$label $name" }
        }
        foreach ($window in $w) {
            $events = @($t.Events | Select-Object -Skip $window.EventOffset -First $window.EventCount)
            if ($window.Start -ge $window.End -or $window.Outcome.Error.Category -eq 'Canceled' -or
                @($events.Name -eq 'RequestStart').Count -ne 1 -or @($events.Name -eq 'RequestStop').Count -ne 1) { throw "$label events" }
        }
        $measured = @($events.Name -eq 'RequestHeadersStart').Count
        if ($w.Count -eq 2) {
            if ($w[0].CallId -ne 'warmup' -or $w[0].Outcome.Status -ne 200 -or $w[0].End -gt $w[1].Start) { throw "$label warmup" }
            if ($s.Scenario.Session.Warmup -ne 'Keep' -and $t.Connections[0].Session.Stages[-1].Tick -gt $w[1].Start) { throw "$label barrier" }
            if ($s.Scenario.Session.Warmup -like 'Idle*' -and ($t.Session.ReleaseTick -lt $w[0].End -or
                $t.Session.ReleaseTick -gt $t.Connections[0].Session.Stages[-1].Tick)) { throw "$label idle" }
        }
        $body = $started = $received = $complete = $warmCount = 0
        foreach ($c in $t.Connections) {
            $stages = $c.Session.Stages
            if ($stages[0].Name -ne 'Accept' -or $stages[-1].Name -ne 'Disposed' -or
                $c.End -notin 'ShutdownSend','ResetRequested','PeerClosed' -or
                $c.StartedRequests -ne @($stages.Name -eq 'RequestStart').Count) { throw "$label socket" }
            if ($c.End -eq 'ResetRequested' -and ($stages.Name -contains 'SocketCloseZero') -ne $id.StartsWith('X')) { throw "$label close mode" }
            $started += $c.StartedRequests
            $size = $done = 0
            foreach ($r in $c.Session.Receipts) {
                $h = $r.Headers
                $received++
                $size += $h.HeaderBytes + $r.BodyBytes
                $body += $r.BodyBytes
                if ($h.CallId -eq 'warmup') { $warmCount++ }
                elseif ($h.CallId -ne 'measured' -or $h.Method -ne $s.Scenario.Method) { throw "$label identity" }
                if ($r.BodyBytes -gt [int]$h.ContentLength -or ($null -ne $r.CompleteTick) -ne ($r.BodyBytes -eq [int]$h.ContentLength)) { throw "$label body" }
                if ($null -ne $r.CompleteTick) {
                    if ($r.CompleteTick -lt $r.HeaderTick -or $c.Requests[$done].CallId -ne $h.CallId) { throw "$label chronology" }
                    $done++
                }
            }
            if ($c.ReceivedBytes -ne $size -or $c.Requests.Count -ne $done -or
                $c.SentBytes -ne [int](($stages | Where-Object Name -eq Write | Measure-Object Bytes -Sum).Sum)) { throw "$label framing" }
            $complete += $done
        }
        foreach ($op in $t.Session.Operations) {
            if ($op.End -lt $op.Start -or ($null -eq $op.Bytes) -eq ($null -eq $op.Error)) { throw "$label stream" }
        }
        if ($t.HeaderBlocks -ne $received -or $t.Started -ne $started -or $t.BodyBytes -ne $body -or
            $t.Complete -ne $complete -or $warmCount -ne ($w.Count - 1)) { throw "$label totals" }
        $trials++
        $calls += $w.Count
        $warm += $warmCount
        $tcp += $t.Tcp
        $blocks += $received
        $full += $complete
        $attempts += $measured
        "tcp=$($t.Tcp) measured=$measured/$($received-$warmCount)/$($complete-$warmCount) $($w[-1].Outcome.Status)$($w[-1].Outcome.Error.Category) $($w[-1].Outcome.Error.Inner.Inner.SocketErrorCode)"
    }
    $summary | Group-Object | ForEach-Object { "$id $($_.Count) x $($_.Name)" }
}
"trials=$trials calls=$calls warmup=$warm tcp=$tcp headers=$blocks full=$full measured=$attempts/$($blocks-$warm)/$($full-$warm)"
