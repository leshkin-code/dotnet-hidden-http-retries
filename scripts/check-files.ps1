$ErrorActionPreference = 'Stop'
$files = git ls-files --cached --others --exclude-standard
if ($LASTEXITCODE -ne 0 -or !$files) { throw 'Cannot list repository files' }
foreach ($path in $files) {
    if ($path -match '(^|/)(bin|obj|results|\.env)(/|$)|\.(zip|dll|exe|pfx|pem|key|dmp|pdb)$') { throw "Unexpected artifact: $path" }
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $path))
    if ($bytes -contains 0) { throw "Binary data: $path" }
    $content = [Text.Encoding]::UTF8.GetString($bytes)
    if ($content -cmatch '-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----|AKIA[A-Z0-9]{16}|gh[pousr]_[A-Za-z0-9]{36}|github_pat_[A-Za-z0-9_]{40,}') {
        throw "Possible secret in $path"
    }
}
Write-Output "Checked $($files.Count) files"
