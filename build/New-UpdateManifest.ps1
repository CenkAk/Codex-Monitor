param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$ArtifactUrl,
    [Parameter(Mandatory)][ValidateSet('stable','beta')][string]$Channel,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$NotesFile,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$CertificateThumbprint,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$file=Get-Item -LiteralPath $Installer
$expected="Kesila-Codex-Monitor-v$Version-win-x64-Setup.exe"
$uri=[uri]$ArtifactUrl
if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(?:(?:0|[1-9][0-9]*|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*))*))?$' -or
    ($Channel -eq 'stable' -and $Version.Contains('-')) -or $file.Name -cne $expected -or
    !$uri.IsAbsoluteUri -or $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.Fragment -or
    $uri.Segments[-1] -cne $expected -or $expected.Length -gt 200 -or $file.Length -le 0 -or
    $file.Length -gt 512MB) { throw 'Invalid version, channel, installer or direct HTTPS artifact URL.' }
$notes=Get-Content -LiteralPath $NotesFile -Raw
if ($null -eq $notes) { $notes = '' }
if ($notes.Length -gt 16384 -or $notes -match '[\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]') { throw 'Release notes contain invalid characters or exceed the signed manifest length limit.' }
$destination=(New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$manifest=Join-Path $destination "$Channel.json"
$signature=$manifest+'.sig'
if ((Test-Path -LiteralPath $manifest) -or (Test-Path -LiteralPath $signature)) { throw 'Use a clean manifest output directory.' }
$cert=Get-Item -LiteralPath ('Cert:/CurrentUser/My/'+$CertificateThumbprint)
$rsa=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
if (!$rsa) { throw 'A supported RSA private key must be available in the signing certificate store.' }
try {
    if ($rsa.KeySize -lt 2048 -or $rsa.KeySize -gt 8192) { throw 'Use an RSA key from 2048 to 8192 bits.' }
    $json=[ordered]@{schemaVersion=1;channel=$Channel.ToLowerInvariant();version=$Version;releaseNotes=$notes;artifact=[ordered]@{
        name=$file.Name;url=$uri.AbsoluteUri;sizeBytes=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant()
    }} | ConvertTo-Json -Depth 4 -Compress
    $utf8=[Text.UTF8Encoding]::new($false)
    $bytes=$utf8.GetBytes($json)
    if ($bytes.Length -gt 64KB) { throw 'Encoded release metadata exceeds the signed manifest size limit.' }
    $public=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
    try { $spki=[Convert]::ToBase64String($public.ExportSubjectPublicKeyInfo()) } finally { $public.Dispose() }
    $signed=$rsa.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes($manifest,$bytes)
    [IO.File]::WriteAllText($signature,[Convert]::ToBase64String($signed),$utf8)
    [IO.File]::WriteAllText((Join-Path $destination 'release-public-key.spki.txt'),$spki,$utf8)
    Get-Item -LiteralPath $manifest,$signature
} finally { $rsa.Dispose() }
