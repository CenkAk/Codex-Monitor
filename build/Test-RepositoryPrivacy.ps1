[CmdletBinding()]
param([string[]]$CandidatePath)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Find-CheckoutFiles([string]$Directory) {
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Force) {
        if ($Directory -eq $root -and $item.Name -eq '.git') { continue }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'A reparse point is present in the checkout.'
        }
        if ($item.PSIsContainer) { Find-CheckoutFiles $item.FullName }
        else { [IO.Path]::GetRelativePath($root, $item.FullName) }
    }
}
$paths = if ($CandidatePath) { $CandidatePath } else { @(Find-CheckoutFiles $root) }

$rules = [ordered]@{
    'Private key block' = '-----BEGIN (?:OPENSSH |RSA |EC |ENCRYPTED |DSA )?PRIVATE KEY-----'
    'GitHub access token' = '(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})'
    'OpenAI key pattern' = 'sk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{32,}'
    'Cloud access key pattern' = '(?:AKIA|ASIA)[A-Z2-7]{16}'
    'Windows user profile path' = '[A-Za-z]:[/\\]+Users[/\\]+(?!Public\b|Default\b|Example\b)[^/\\\s"''<>]+'
}
$findings = [Collections.Generic.List[string]]::new()
foreach ($candidate in $paths) {
    $relative = $candidate.Replace('\', '/')
    if ([IO.Path]::IsPathRooted($relative) -or $relative.Contains(':') -or
        $relative -match '(?:^|/)\.{1,2}(?:/|$)') {
        throw 'Repository scan paths must be relative to the checkout.'
    }
    if ($relative -match '(?:^|/)(?:\.validation|\.venv|artifacts|Upgrade backups|__pycache__|bin|obj)/' -or
        $relative -match '(?i)(?:\.(?:sqlite3?|db)(?:-[^/]+)?|\.(?:jsonl|ndjson|log|etl|dmp|pfx|p12|pem|key|zip|dll|exe|pdb))$' -or
        $relative -match '(?:^|/)(?:auth\.json|credentials\.json|preferences\.reg|kesila-(?:quota-history|diagnostics)[^/]*|\.env(?:\.(?!example$)[^/]+)?)$') {
        $findings.Add('Excluded data or generated artifact is present in the release candidates.')
        continue
    }
    $path = Join-Path $root $relative
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'A release candidate file is missing.' }
    $file = Get-Item -LiteralPath $path
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        $findings.Add('A reparse point is present in the release candidates.')
        continue
    }
    if ($file.Extension -in '.ico', '.png') { continue }
    if ($file.Length -gt 2MB) {
        $findings.Add('An unreviewed file larger than 2 MiB is present in the release candidates.')
        continue
    }
    $body = [IO.File]::ReadAllText($path)
    foreach ($rule in $rules.GetEnumerator()) {
        if ([regex]::IsMatch($body, $rule.Value, [Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
            $findings.Add($rule.Key)
        }
    }
}
if ($findings.Count) {
    foreach ($result in $findings | Group-Object) {
        Write-Warning ("{0} ({1} candidate match(es))" -f $result.Name, $result.Count)
    }
    throw 'Repository privacy scan flagged candidates for local review. Candidate filenames and matching text are suppressed.'
}
Write-Host "Repository privacy scan found no indicator matches in $($paths.Count) release candidates."
