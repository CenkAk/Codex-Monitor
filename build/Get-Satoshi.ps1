$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$files = @(
    @{ Entry = 'Satoshi_Complete/Fonts/TTF/Satoshi-Variable.ttf'; Path = 'src/Kesila.Monitor/Assets/Fonts/Satoshi-Variable.ttf'; Hash = '02AD131926AA46D282B6AF73AD2BCAECB0EC6EF3B830A2F08DCABEF44F1140FF' },
    @{ Entry = 'Satoshi_Complete/License/FFL.txt'; Path = 'licenses/Satoshi-FFL.txt'; Hash = '145E7FE2429A3336BA215C070EF722000E01348A3E1BAAA127E871BB5012F554' }
)
function Test-Input($inputFile) {
    $destination = Join-Path $root $inputFile.Path
    if (!(Test-Path -LiteralPath $destination -PathType Leaf)) { return $false }
    if ((Get-FileHash -LiteralPath $destination).Hash -ne $inputFile.Hash) { throw "Unexpected Satoshi input bytes at $destination" }
    return $true
}
$missing = @($files | Where-Object { !(Test-Input $_) })
if (!$missing.Count) { return }
$archive = Join-Path ([IO.Path]::GetTempPath()) ('Kesila-Satoshi-' + [guid]::NewGuid().ToString('N') + '.zip')
try {
    Invoke-WebRequest -Uri 'https://api.fontshare.com/v2/fonts/download/satoshi' -OutFile $archive
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($file in $missing) {
            $entry = $zip.GetEntry($file.Entry)
            if ($null -eq $entry -or $entry.Length -gt 2MB) { throw "Missing or oversized Fontshare entry $($file.Entry)" }
            $destination = Join-Path $root $file.Path
            New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
            $temporary = $destination + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
            try {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $temporary)
                if ((Get-FileHash -LiteralPath $temporary).Hash -ne $file.Hash) { throw "Unexpected Fontshare entry digest $($file.Entry)" }
                [IO.File]::Move($temporary, $destination)
            } finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
        }
    } finally { $zip.Dispose() }
} finally { if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive } }
