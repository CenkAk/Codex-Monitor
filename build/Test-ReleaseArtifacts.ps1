[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$')][string]$Version,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $OutputDirectory).Path
$base = "Kesila-Codex-Monitor-v$Version-win-x64"
$expected = @("$base.zip", "$base.sbom.json")
if (!$SkipInstaller) { $expected += "$base-Setup.exe" }

$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($line in Get-Content -LiteralPath (Join-Path $folder "$base.sha256")) {
    if ($line -cnotmatch '^([0-9a-f]{64})  ([A-Za-z0-9.-]+)$') { throw 'Invalid checksum line.' }
    $hash, $name = $Matches[1], $Matches[2]
    if ($name -cnotin $expected -or !$seen.Add($name)) { throw 'Unexpected or duplicate release checksum entry.' }
    if ((Get-FileHash -LiteralPath (Join-Path $folder $name)).Hash -ine $hash) {
        throw "Release checksum mismatch for $name."
    }
}
if ($seen.Count -ne $expected.Count) { throw 'The checksum file does not cover every required release artifact.' }
if (!$SkipInstaller) {
    $setup = Get-Item -LiteralPath (Join-Path $folder "$base-Setup.exe")
    if ($setup.VersionInfo.ProductVersion.TrimEnd(' ') -cne $Version -or
        $setup.VersionInfo.CompanyName.TrimEnd(' ') -cne 'Kesila Studio') {
        throw 'Setup publisher or product version does not match the release.'
    }
}

$sbom = Get-Content -LiteralPath (Join-Path $folder "$base.sbom.json") -Raw | ConvertFrom-Json
if ($sbom.bomFormat -cne 'CycloneDX' -or $sbom.specVersion -cne '1.6' -or
    $sbom.metadata.component.version -cne $Version -or !$sbom.components) {
    throw 'The release SBOM version or component inventory is missing or unexpected.'
}

$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $folder "$base.zip"))
try {
    $members = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $zip.Entries) {
        $name = $entry.FullName
        if (!$name.StartsWith("$base/", [StringComparison]::Ordinal) -or
            @($name.Split('/') | Where-Object { $_ -in '', '.', '..' -or $_ -match '[\x00-\x1f\\:<>|?*"]|[. ]$' }).Count -or
            !$members.Add($name)) {
            throw 'Unexpected or duplicate Windows path in the portable ZIP.'
        }
    }
    foreach ($file in 'KesilaCodexMonitor.exe', 'KesilaCodexMonitor.dll', 'THIRD_PARTY_NOTICES.md',
        'licenses/dotnet-notices.txt', 'licenses/windows-app-sdk-notices.txt') {
        if (!$members.Contains("$base/$file")) { throw "Missing portable release file $file." }
    }
    $satoshi = @{
        'licenses/Satoshi-FFL.txt' = '145E7FE2429A3336BA215C070EF722000E01348A3E1BAAA127E871BB5012F554'
        'Assets/Fonts/Satoshi-Variable.ttf' = '02AD131926AA46D282B6AF73AD2BCAECB0EC6EF3B830A2F08DCABEF44F1140FF'
    }
    foreach ($file in $satoshi.Keys) {
        $entry = $zip.GetEntry("$base/$file")
        if (!$entry -or $entry.Length -gt 2MB) { throw "Missing or oversized portable file $file." }
        $stream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -cne $satoshi[$file]) { throw "Portable file digest mismatch for $file." }
        } finally { $stream.Dispose() }
    }
} finally { $zip.Dispose() }
Write-Host "Verified $Version checksums, setup metadata, CycloneDX inventory, portable ZIP paths and Satoshi bytes."
