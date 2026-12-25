# PowerShell 7. Validate persisted measurements independently of retry multiplicity.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../experiments'
$plans = @{}
$all = foreach ($stage in '004C','006') {
    $base = Join-Path $root "HTTP-RETRY-$stage"
    $count = if ($stage -eq '006') { 2 } else { 6 }
    $output = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '../results'))
    $temp = Join-Path $output.FullName "http-retry-$([guid]::NewGuid()).csv"
    & "$PSScriptRoot/check-comparison.ps1" -Directory "$base/raw" -ExpectedConfigurations $count -Csv $temp | Out-Null
    $expected = Import-Csv "$base/summary.csv"
    $actual = Import-Csv $temp
    if ($actual.Count -ne 80 * $count -or (Compare-Object $actual $expected -Property $actual[0].PSObject.Properties.Name)) {
        throw "$stage CSV mismatch"
    }
    foreach ($file in Get-ChildItem "$base/raw" -Recurse -Filter 'V*.json') {
        $series = Get-Content $file -Raw | ConvertFrom-Json
        $plan = $series.Scenario | ConvertTo-Json -Compress -Depth 10
        $id = $series.Scenario.Id
        if ($plans[$id] -and $plans[$id] -ne $plan) { throw "$id plan changed" }
        $plans[$id] = $plan
        if ($stage -eq '006') {
            $os = $file.Directory.Parent.Name
            $envFile = Get-Content "$base/environments/$os-net11.json" -Raw | ConvertFrom-Json
            if ($envFile.Runtime -ne '11.0.0' -or $envFile.BuildSdk -ne '11.0.100' -or
                ($envFile.OS -like '*Windows*') -ne ($os -eq 'windows') -or
                ($series.Trials[0].Worker | ConvertTo-Json -Compress) -ne ($envFile | ConvertTo-Json -Compress)) {
                throw "$id environment mismatch"
            }
        }
    }
    $actual
}
if ($plans.Count -ne 16) { throw 'Scenario coverage' }
$metrics = 'Calls','Warmup','Tcp','Attempts','Blocks','Complete','Bytes','Outcome','Socket','Changes','Duplicates'
foreach ($group in $all | Group-Object Id | Sort-Object Name) {
    $variants = @($group.Group | Group-Object -Property $metrics)
    if ($group.Count -ne 40) { throw "$($group.Name) coverage" }
    "$($group.Name) trials=$($group.Count) distinct=$($variants.Count)"
    if ($variants.Count -gt 1) {
        $group.Group | Group-Object -Property (@('OS','Runtime') + $metrics) | Select-Object Count,Name
    }
}
