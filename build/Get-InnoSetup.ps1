param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$target = (New-Item -ItemType Directory -Path $Destination -Force).FullName
$download = Join-Path $target 'innosetup-6.7.4.exe'
$compiler = Join-Path $target 'compiler/ISCC.exe'
if (Test-Path -LiteralPath $compiler) { throw 'Use a clean tool destination or pass the verified compiler directly to Build-Release.ps1.' }
Invoke-WebRequest 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe' -OutFile $download
$signature = Get-AuthenticodeSignature -LiteralPath $download
if ((Get-FileHash -LiteralPath $download).Hash -ne 'A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C' -or
    $signature.Status -ne 'Valid' -or $signature.SignerCertificate.GetNameInfo('SimpleName', $false) -ne 'Pyrsys B.V.') {
    throw 'The downloaded Inno Setup package did not match the pinned digest and trusted publisher.'
}
$arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /DIR="' + (Split-Path -Parent $compiler) + '"'
$install = Start-Process -FilePath $download -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($install.ExitCode -ne 0 -or !(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Inno Setup compiler provisioning failed.' }
Write-Output $compiler
