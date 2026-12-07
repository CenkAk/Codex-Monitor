[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$CompilerPath,
    [Parameter(Mandatory)]
    [string]$WorkDirectory
)

$ErrorActionPreference = 'Stop'
$compiler = (Resolve-Path -LiteralPath $CompilerPath).ProviderPath
$fixtureId = [Guid]::NewGuid().ToString('N')
$testDirectory = (New-Item -ItemType Directory -Path (Join-Path $WorkDirectory $fixtureId) -Force).FullName
$pipePrefix = "Kesila.CodexMonitor.InstallerVerification.$fixtureId."
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$pipeName = "$pipePrefix$session"
$probePath = Join-Path $testDirectory 'KesilaInstallerPipeProbe.exe'
$resultPath = Join-Path $testDirectory 'pipe-result.txt'
$testLog = Join-Path $testDirectory 'pipe-probe.log'

$lifecycle = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Lifecycle.iss')).
    Replace('Kesila.CodexMonitor.Maintenance.v1.', $pipePrefix)
$probe = @'
#define AppVersion "0.7.0"
[Setup]
AppId=KesilaMonitorInstallerPipeProbe
AppName=Kesila Monitor Installer Pipe Probe
AppVersion=0.7.0
DefaultDirName={tmp}\KesilaInstallerPipeProbe
Uninstallable=no
PrivilegesRequired=lowest
DisableStartupPrompt=yes
OutputBaseFilename=KesilaInstallerPipeProbe
[Code]
'@
$entryPoint = @'

function InitializeSetup: Boolean;
var
  Reply: String;
begin
  if AskMonitorToExit then Reply := 'accepted' else Reply := 'refused';
  if not SaveStringToFile(ExpandConstant('{src}\pipe-result.txt'), Reply, False) then
    Log('The fixture could not write its result.');
  Result := False;
end;
'@
$source = Join-Path $testDirectory 'TestPipe.iss'
Set-Content -LiteralPath $source -Encoding utf8 -Value ($probe + "`r`n" + $lifecycle + $entryPoint)
& $compiler /Qp "/O$testDirectory" $source
if ($LASTEXITCODE -ne 0) { throw "Fixture compilation failed with exit code $LASTEXITCODE." }

function Invoke-PipeProbe([Nullable[byte]]$Response) {
    if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
    $hasServer = $null -ne $Response
    $server = $null
    $process = $null
    try {
        if ($hasServer) {
            $options = [IO.Pipes.PipeOptions]::Asynchronous -bor [IO.Pipes.PipeOptions]::CurrentUserOnly
            $server = [IO.Pipes.NamedPipeServerStream]::new(
                $pipeName, [IO.Pipes.PipeDirection]::InOut, 1, [IO.Pipes.PipeTransmissionMode]::Byte, $options)
            $connection = $server.WaitForConnectionAsync()
        }
        $process = Start-Process $probePath -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
            ('/LOG="{0}"' -f $testLog)) -WindowStyle Hidden -PassThru
        if ($hasServer) {
            if (!$connection.Wait(8000)) {
                if (Test-Path -LiteralPath $testLog) { Get-Content -LiteralPath $testLog | Write-Host }
                throw 'Setup did not reach the fixture pipe.'
            }
            $request = [byte[]]::new(1)
            $read = $server.ReadAsync($request, 0, 1)
            if (!$read.Wait(8000) -or $read.Result -ne 1 -or $request[0] -ne 1) {
                throw 'The installer did not send shutdown byte 0x01.'
            }
            Start-Sleep -Milliseconds 100
            $server.WriteByte($Response)
            $server.Dispose()
            $server = $null
        }
        if (!$process.WaitForExit(8000)) { throw 'The installer pipe probe did not terminate.' }
        return Get-Content -Raw -LiteralPath $resultPath
    } finally {
        if ($server) { $server.Dispose() }
        if ($process) { $process.Dispose() }
    }
}

if ((Invoke-PipeProbe 1) -ne 'accepted') { throw 'The installer did not accept response 0x01.' }
if ((Invoke-PipeProbe 0) -ne 'refused') { throw 'The installer should refuse response 0x00.' }
if ((Invoke-PipeProbe $null) -ne 'refused') { throw 'The installer should refuse when no pipe is available.' }
'Installer maintenance pipe passed acceptance, refusal, and legacy/no-listener checks.'
