$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../experiments'
$tables=Get-Content "$PSScriptRoot/../docs/publications/evidence-tables.md"
$totals=foreach($stage in '002','003','004A','004B','004B-X','004C','006'){
    $sub=if($stage -eq '004B-X'){'004B/supplemental'}else{"$stage/raw"}
    $all=foreach($f in Get-ChildItem "$root/HTTP-RETRY-$sub" -Recurse -Filter *.json){
        $s=Get-Content $f -Raw|ConvertFrom-Json
        if($s.Trials.Count -ne 5 -or !$s.Environment.ProcessPerTrial){throw $f}
        foreach($t in $s.Trials){
            if ($null -eq $t.HeaderBlocks -and $t.Started -ne $t.Complete) { throw "$f cannot infer blocks" }
            $blocks=if($null -ne $t.HeaderBlocks){$t.HeaderBlocks}else{@($t.Connections|ForEach-Object {$_.Requests}).Count}
            [pscustomobject]@{Runs=1;Calls=$t.SendAsync;Warm=@($t.Session.Calls|Where-Object CallId -eq 'warmup').Count;TCP=$t.Tcp;Attempts=$t.RequestHeadersStart;Blocks=$blocks;Full=$t.Complete;Changes=$t.Changes;Duplicates=$t.Duplicates}
        }
    }
    $values=[ordered]@{Stage=$stage}
    foreach($key in $all[0].PSObject.Properties.Name){
        $sum=$all | Where-Object { $null -ne $_.$key } | Measure-Object -Property $key -Sum
        $values[$key]=if($sum.Count){[int]$sum.Sum}else{'—'}
    }
    [pscustomobject]$values
}
function Confirm-Row($cells) {
    $row = '| ' + ($cells -join ' | ') + ' |'
    if ($tables -cnotcontains $row) { throw "Missing publication row $row" }
}
foreach ($t in $totals) { Confirm-Row $t.PSObject.Properties.Value }
$sumRow = @('JSON')
foreach ($key in $totals[0].PSObject.Properties.Name | Select-Object -Skip 1) {
    $sumRow += ($totals | Where-Object { $_.$key -ne '—' } | Measure-Object -Property $key -Sum).Sum
}
Confirm-Row $sumRow
$rows=Import-Csv "$root/HTTP-RETRY-004C/summary.csv","$root/HTTP-RETRY-006/summary.csv"
if ($rows.Count -ne 640 -or ($rows | Group-Object Id).Count -ne 16) { throw 'Unexpected CSV coverage' }
foreach ($g in $rows | Group-Object Id) {
    if ($g.Count -ne 40) { throw $g.Name }
    foreach ($r in $g.Group) {
        Confirm-Row @($r.Id,$r.Attempts,$r.Blocks,$r.Complete,$r.Tcp,$r.Bytes,$r.Outcome,$r.Socket,$r.Changes,$r.Duplicates)
    }
}
$totals | Format-Table -AutoSize
