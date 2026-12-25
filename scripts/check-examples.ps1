param([ValidateSet('net10.0','net11.0')][string]$Framework = 'net10.0', [string]$Runtime)
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $projects = @(Get-ChildItem examples -Directory -Filter '0?-*' | Sort-Object Name)
    if ($projects.Count -ne 5) { throw 'Expected five examples' }
    foreach ($project in $projects) {
        $name = 'Example' + $project.Name.Substring(0,2)
        $dll = Join-Path $project.FullName "bin/Release/$Framework/$name.dll"
        $options = @()
        if ($Runtime) {
            if ("net$(([version]$Runtime).Major).0" -ne $Framework) { throw 'Runtime and framework differ' }
            $options = @('--fx-version', $Runtime)
        }
        $lines = dotnet @options $dll
        if ($LASTEXITCODE) { throw "$project failed" }
        $patterns = switch ($project.Name.Substring(0,2)) {
            '01' { '^calls=1 tcp=[1-9]\d* complete=[1-9]\d*$' }
            '02' { '^empty=False complete=', '^empty=True complete=' }
            '03' { '^RequestStart=1$', '^RequestHeadersStart=[1-9]', '^serverComplete=[1-9]' }
            '04' { '^HeadersClose blocks=[1-9]', '^RetrySuccess blocks=[1-9]' }
            '05' { '^plain received=2 changes=2 results=1,2$', '^guarded received=2 changes=1 results=1,1$', '^changedParameters=409$' }
        }
        foreach ($pattern in $patterns) {
            if (!($lines -match $pattern)) { throw "$project missing $pattern" }
        }
        "$($project.Name) OK"
    }
} finally { Pop-Location }
