[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)

$ErrorActionPreference = 'Stop'
$tag = $env:GITHUB_REF_NAME
if ($env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or $env:GITHUB_REF_TYPE -ne 'tag' -or
    $tag -cnotmatch '^v[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$' -or
    $env:GITHUB_REPOSITORY -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$' -or
    !$env:RELEASE_DRAFT_TOKEN) {
    throw 'Draft creation requires a manually dispatched tagged GitHub Actions run.'
}
$version = $tag.Substring(1)
$root = Split-Path -Parent $PSScriptRoot
$projectVersion = ([xml](Get-Content -LiteralPath (Join-Path $root 'src/Kesila.Monitor/Kesila.Monitor.csproj') -Raw)).Project.PropertyGroup.Version
if ($version -cne $projectVersion) { throw 'The tag and application version differ.' }
& (Join-Path $PSScriptRoot 'Test-ReleaseArtifacts.ps1') -OutputDirectory $ArtifactDirectory -Version $version

$base = "Kesila-Codex-Monitor-$tag-win-x64"
$files = @("$base-Setup.exe", "$base.zip", "$base.sha256", "$base.sbom.json")
$headers = @{
    Authorization = "Bearer $env:RELEASE_DRAFT_TOKEN"
    Accept = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2026-03-10'
}
$api = "https://api.github.com/repos/$env:GITHUB_REPOSITORY"
$null = Invoke-RestMethod -Uri "$api/git/ref/tags/$tag" -Headers $headers -MaximumRedirection 0
$notes = Get-Content -LiteralPath (Join-Path $root 'RELEASE_NOTES.md') -Raw
$body = @{
    tag_name = $tag
    name = "Kesila Codex Monitor $tag"
    body = $notes
    draft = $true
    prerelease = $version.Contains('-')
} | ConvertTo-Json -Compress
$release = Invoke-RestMethod -Uri "$api/releases" -Method Post -Headers $headers -ContentType 'application/json' -Body $body -MaximumRedirection 0
if (!$release.draft -or $release.id -notmatch '^[0-9]+$') { throw 'GitHub returned an unexpected release response.' }
$upload = "https://uploads.github.com/repos/$env:GITHUB_REPOSITORY/releases/$($release.id)/assets"
foreach ($file in $files) {
    $item = Get-Item -LiteralPath (Join-Path $ArtifactDirectory $file)
    $request = @{
        Uri = "${upload}?name=$file"
        Method = 'Post'
        Headers = $headers
        InFile = $item.FullName
        ContentType = 'application/octet-stream'
        MaximumRedirection = 0
    }
    $asset = Invoke-RestMethod @request
    $digest = 'sha256:' + (Get-FileHash -LiteralPath $item.FullName).Hash.ToLowerInvariant()
    if ($asset.state -cne 'uploaded' -or $asset.name -cne $file -or $asset.size -ne $item.Length -or $asset.digest -cne $digest) {
        throw 'Draft asset verification failed. Review the unpublished draft before retrying.'
    }
}
Write-Host "Verified all four assets uploaded to the unpublished $tag draft."
