[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$PublishDirectory,
    [Parameter(Mandatory)]
    [string]$OutputDirectory,
    [string]$CompilerPath,
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$')]
    [string]$AppVersion
)

$ErrorActionPreference = 'Stop'

$payload = (Resolve-Path -LiteralPath $PublishDirectory).ProviderPath
$app = Get-Item -LiteralPath (Join-Path $payload 'KesilaCodexMonitor.exe')
$applicationVersion = $app.VersionInfo.ProductVersion.Split('+')[0]
if (!$AppVersion) {
    $project = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/Kesila.Monitor/Kesila.Monitor.csproj'
    $AppVersion = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
}
$core, $prerelease = $AppVersion -split '-', 2
if ($core.Split('.') | Where-Object { [decimal]$_ -gt 65535 }) {
    throw 'Windows executable version components must be between 0 and 65535.'
}
if ($prerelease -and ($prerelease.Split('.') | Where-Object { $_ -cmatch '^0[0-9]+$' })) {
    throw 'Numeric prerelease identifiers cannot contain leading zeroes.'
}
$windowsVersion = "$core.0"
if ($applicationVersion -cne $AppVersion) {
    throw "Published executable version '$applicationVersion' does not match '$AppVersion'."
}
foreach ($file in @('KesilaCodexMonitor.dll', 'coreclr.dll', 'Microsoft.WinUI.dll', 'Microsoft.ui.xaml.dll', 'Assets/Branding/Kesila.ico')) {
    if (!(Test-Path -LiteralPath (Join-Path $payload $file) -PathType Leaf)) {
        throw "The publish folder is missing '$file'. Build the complete self-contained Windows x64 payload."
    }
}

if (!$CompilerPath) {
    $compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compiler) {
        $CompilerPath = $compiler.Source
    } else {
        $candidates = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe"
        )
        $CompilerPath = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if (!$CompilerPath) { throw 'Inno Setup compiler not found. Supply -CompilerPath or put ISCC.exe on PATH.' }
$compilerExecutable = (Resolve-Path -LiteralPath $CompilerPath).ProviderPath
$destination = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$setupName = "Kesila-Codex-Monitor-v$AppVersion-win-x64-Setup.exe"
if ((Join-Path $payload $setupName) -eq (Join-Path $destination $setupName) -or
    $destination.StartsWith($payload.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Put the output installer outside the publish directory.'
}

& $compilerExecutable "/DAppVersion=$AppVersion" "/DWindowsVersion=$windowsVersion" "/DPublishDirectory=$payload" "/O$destination" (Join-Path $PSScriptRoot 'Kesila.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE." }
Get-Item -LiteralPath (Join-Path $destination $setupName)
