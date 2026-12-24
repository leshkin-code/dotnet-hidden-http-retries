param(
    [string]$Directory = "$PSScriptRoot/../experiments/HTTP-RETRY-004C/raw",
    [ValidateRange(1,100)][int]$Iterations = 5,
    [ValidatePattern('^V(0[1-9]|1[0-6])$')][string]$Case,
    [string]$Csv,
    [int]$ExpectedConfigurations
)
$ErrorActionPreference = 'Stop'
$groups = @(Get-ChildItem -LiteralPath $Directory -Filter 'V*.json' -Recurse -File | Group-Object DirectoryName)
if (!$groups.Count -or ($ExpectedConfigurations -and $groups.Count -ne $ExpectedConfigurations)) { throw 'Configuration count' }
$plans = @{}
$builds = @{}
$ids = if ($Case) { $Case } else { 1..16 | ForEach-Object { 'V{0:00}' -f $_ } }
$rows = foreach ($group in $groups) {
    $meta = $null
    if (!$Case -and $group.Count -ne 16) { throw "Incomplete series $($group.Name)" }
    foreach ($id in $ids) {
        $s = Get-Content -LiteralPath (Join-Path $group.Name "$id.json") -Raw | ConvertFrom-Json
        $p = $s.Scenario
        $e = $s.Environment
        $plan = $p | ConvertTo-Json -Depth 8 -Compress
        if ($plans[$id] -and $plans[$id] -ne $plan) { throw "$id plan mismatch" }
        $plans[$id] = $plan
        $warm = [int]($id -in 'V12','V13')
        if ($p.Id -ne $id -or $p.Calls -ne 1+$warm -or $s.Trials.Count -ne $Iterations -or !$e.ProcessPerTrial) { throw "$id plan" }
        $i = 0
        foreach ($t in $s.Trials) {
            $i++
            $w = $t.Worker
            $label = "$id/$i $($w.Runtime)"
            $signature = $w | ConvertTo-Json -Compress
            if (!$meta) { $meta = $signature }
            $major = ([version]$w.Runtime).Major
            if ($meta -ne $signature -or $w.Framework -ne ".NETCoreApp,Version=v$major.0" -or
                $e.Runtime -ne ".NET $($w.Runtime)" -or $w.HttpInformational -notlike "$($w.Runtime)+*" -or
                $w.HttpVersion -ne '1.1' -or $w.Configuration -ne 'Release' -or $w.Architecture -ne 'X64' -or
                $w.HttpSha256 -notmatch '^[A-F0-9]{64}$' -or $w.RunnerSha256 -notmatch '^[A-F0-9]{64}$') { throw "$label identity" }
            foreach ($key in 'BuildSdk','HttpAssembly','HttpFile','HttpInformational','OS','Architecture','Configuration','HttpVersion','StopwatchFrequency') {
                if (!$w.$key -or $w.$key -ne $e.$key) { throw "$label $key" }
            }
            if ($builds[$major] -and $builds[$major] -ne $w.RunnerSha256) { throw "$label different runner build" }
            $builds[$major] = $w.RunnerSha256
            if ($t.Iteration -ne $i -or $t.CaseId -ne $id -or $t.SendAsync -ne $p.Calls -or $t.Outcomes.Count -ne $p.Calls -or
                $t.RequestStart -ne $p.Calls -or $t.Tcp -lt 1 -or $t.Tcp -ne $t.Connections.Count -or
                $t.Tcp -ne @($t.Connections.Id | Sort-Object -Unique).Count -or $t.Outcomes.Error.Category -contains 'Canceled') { throw "$label counters" }
            foreach ($name in 'RequestStart','RequestHeadersStart','RequestHeadersStop','RequestContentStart','RequestContentStop') {
                if ($t.$name -ne @($t.Events.Name -eq $name).Count) { throw "$label $name" }
            }
            $full = $bytes = $blocks = $changes = $duplicates = $warmFull = 0
            foreach ($c in $t.Connections) {
                if ($c.End -in 'Deadline','Unsupported','Rejected','IoError','Pending') { throw "$label $($c.End)" }
                $full += $c.Requests.Count
                $warmFull += @($c.Requests | Where-Object CallId -eq 'warmup').Count
                if ($c.Exchange) {
                    $blocks += [int]($null -ne $c.Exchange.Headers)
                    $bytes += $c.Exchange.BodyBytes
                } elseif ($c.Session) {
                    $blocks += $c.Session.Receipts.Count
                    foreach ($r in $c.Session.Receipts) { $bytes += $r.BodyBytes }
                } else {
                    $blocks += $c.Requests.Count
                    foreach ($r in $c.Requests) { $bytes += [int]$r.ContentLength }
                }
                if ($c.Operation.Applied) { $changes++ }
                if ($c.Operation.Duplicate) { $duplicates++ }
            }
            if ($warmFull -ne $warm -or ($warm -and $t.Outcomes[0].Status -ne 200) -or $full -ne $t.Complete -or
                $blocks -ne $t.HeaderBlocks -or $blocks -ne $t.Started -or $bytes -ne $t.BodyBytes -or $blocks -le $warm -or
                $t.RequestHeadersStart -le $warm -or $full -gt $blocks) { throw "$label receipts" }
            if ($id -in 'V15','V16' -and ($t.Changes -ne $changes -or $t.Duplicates -ne $duplicates)) { throw "$label operations" }
            $warmAttempts = 0
            if ($warm) {
                $window = $t.Session.Calls[0]
                if ($window.CallId -ne 'warmup' -or $window.EventOffset -ne 0 -or $window.EventCount -lt 1) { throw "$label warmup" }
                $warmAttempts = @($t.Events[0..($window.EventCount-1)] | Where-Object Name -eq RequestHeadersStart).Count
                if (!$warmAttempts -or $warmAttempts -ge $t.RequestHeadersStart) { throw "$label event window" }
            }
            $o = $t.Outcomes[-1]
            $errorChain = $o.Error
            $socket = 'NOT AVAILABLE'
            while ($errorChain) {
                if ($errorChain.SocketErrorCode) { $socket = $errorChain.SocketErrorCode }
                $errorChain = $errorChain.Inner | Select-Object -First 1
            }
            [pscustomobject]@{
                OS=$w.OS; Runtime=$w.Runtime; Id=$id; Iteration=$i; Calls=$t.SendAsync; Warmup=$warm; Tcp=$t.Tcp
                Attempts=$t.RequestHeadersStart-$warmAttempts; Blocks=$blocks-$warm; Complete=$full-$warm; Bytes=$bytes
                Outcome=if ($o.Status) { $o.Status } else { $o.Error.Category }
                Socket=$socket; Changes=$t.Changes ?? 'NOT AVAILABLE'; Duplicates=$t.Duplicates ?? 'NOT AVAILABLE'
            }
        }
    }
}
if ($Csv) { $rows | Export-Csv -LiteralPath $Csv -NoClobber }
$rows | Group-Object OS,Runtime,Id,Attempts,Blocks,Complete,Tcp,Bytes,Outcome,Socket,Changes,Duplicates |
    Select-Object Count,Name | Format-Table -AutoSize -Wrap
"Checked $($groups.Count) configurations, $(@($rows).Count) trials"
