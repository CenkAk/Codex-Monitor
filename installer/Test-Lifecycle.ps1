[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$CompilerPath,
    [Parameter(Mandatory)]
    [string]$WorkDirectory
)

$ErrorActionPreference = 'Stop'
$fixtureId = [Guid]::NewGuid().ToString('B')
$shortId = $fixtureId.Trim('{}')
$fixtureRoot = (New-Item -ItemType Directory -Path (Join-Path $WorkDirectory $shortId) -Force).FullName
$compiler = (Resolve-Path -LiteralPath $CompilerPath).ProviderPath
$program = Join-Path $fixtureRoot 'Program'
$data = (New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Data')).FullName
$published = (New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Payload')).FullName
$portable = (New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Portable')).FullName
$shortcut = Join-Path $fixtureRoot 'Fixture.lnk'
$registry = "Software\Kesila\InstallerVerification\$shortId"
$preferencesKey = "HKCU:\$registry\Preferences"
$startupKey = "HKCU:\$registry\Startup"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${fixtureId}_is1"
$runName = 'KesilaCodexMonitor'
$setup = Join-Path $fixtureRoot 'Kesila-Codex-Monitor-v0.9.0-win-x64-Setup.exe'
$betaSetup = Join-Path $fixtureRoot 'Kesila-Codex-Monitor-v0.9.0-beta.2-win-x64-Setup.exe'
$interruptedSetup = Join-Path $fixtureRoot 'fixture-interrupted.exe'
$preferences = '{"version":2,"settings":{"startWithWindows":true,"retentionDays":42}}'
$database = Join-Path $data 'quota-history.sqlite3'

function Assert-Condition([bool]$Condition, [string]$Failure) {
    if (!$Condition) { throw $Failure }
}

function Replace-Text([string]$Source, [string]$Original, [string]$Replacement) {
    if (!$Source.Contains($Original)) { throw "Fixture isolation substitution is missing: $Original" }
    return $Source.Replace($Original, $Replacement)
}

function Invoke-Setup([string]$Executable, [string]$Label, [int]$ExpectedExit = 0, [string]$Language = 'en',
    [string[]]$AdditionalArguments = @()) {
    $log = Join-Path $fixtureRoot "$Label.log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LANG=$Language", ('/LOG="{0}"' -f $log)) + $AdditionalArguments
    $process = Start-Process -FilePath $Executable -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    try {
        Assert-Condition ($process.ExitCode -eq $ExpectedExit) "Unexpected $Label exit $($process.ExitCode). See '$log'."
    } finally {
        $process.Dispose()
    }
}

function Current-Executable {
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($shortcut)
    try {
        return $link.TargetPath
    } finally {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($link)
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
}

function Set-HistoryVersion([int]$Version) {
    py -3.12 -c 'import sqlite3,sys; db=sqlite3.connect(sys.argv[1]); db.execute("PRAGMA user_version="+sys.argv[2]); db.close()' $database $Version
    Assert-Condition ($LASTEXITCODE -eq 0) 'Could not create the SQLite fixture.'
}

function Assert-DataPreserved {
    Assert-Condition ((Get-ItemPropertyValue -LiteralPath $preferencesKey -Name 'Preferences') -eq $preferences) 'Original preferences changed.'
    Assert-Condition ((Get-FileHash -LiteralPath $database).Hash -eq $historyHash) 'Original history changed.'
}

$wrapper = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Kesila.iss')
$wrapper = Replace-Text $wrapper '4C80BA7D-B501-4030-8EF0-97758B55FE92' $shortId
$wrapper = Replace-Text $wrapper '{localappdata}\Programs\Kesila Codex Monitor' $program
$wrapper = Replace-Text $wrapper 'AppName=Kesila Codex Monitor' "AppName=Kesila Installer Fixture $shortId"
$wrapper = Replace-Text $wrapper 'UninstallDisplayName=Kesila Codex Monitor' "UninstallDisplayName=Kesila Installer Fixture $shortId"
$wrapper = Replace-Text $wrapper 'Local\Kesila.CodexMonitor.Installer.v1' "Local\Kesila.InstallerVerification.Setup.$shortId"
$wrapperPath = Join-Path $fixtureRoot 'Kesila.iss'
Set-Content -LiteralPath $wrapperPath -Value $wrapper -Encoding utf8

$lifecycle = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Lifecycle.iss')
$lifecycle = Replace-Text $lifecycle '4C80BA7D-B501-4030-8EF0-97758B55FE92' $shortId
$lifecycle = Replace-Text $lifecycle 'Local\Kesila.CodexMonitor.v2' "Local\Kesila.InstallerVerification.Run.$shortId"
$lifecycle = Replace-Text $lifecycle 'Kesila.CodexMonitor.Maintenance.v1.' "Kesila.InstallerVerification.$shortId."
$lifecycle = Replace-Text $lifecycle 'Software\Microsoft\Windows\CurrentVersion\Run' "$registry\Startup"
$lifecycle = Replace-Text $lifecycle "PreferencesKey = 'Software\Kesila\CodexMonitor';" "PreferencesKey = '$registry\Preferences';"
$lifecycle = Replace-Text $lifecycle '{localappdata}\Kesila\CodexMonitor' ($data.Replace("'", "''"))
$lifecycle = Replace-Text $lifecycle '{userprograms}\Kesila Codex Monitor.lnk' ($shortcut.Replace("'", "''"))
Set-Content -LiteralPath (Join-Path $fixtureRoot 'Lifecycle.iss') -Value $lifecycle -Encoding utf8

# Silent setup never launches this harmless stand-in for the monitor application.
$fixtureBranding = New-Item -Force -ItemType Directory -Path (Join-Path $published 'Assets/Branding')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../src/Kesila.Monitor/Assets/Branding/Kesila.ico') -Destination $fixtureBranding.FullName
Copy-Item -LiteralPath "$env:SystemRoot\System32\where.exe" -Destination (Join-Path $published 'KesilaCodexMonitor.exe')
Copy-Item -LiteralPath (Join-Path $published 'KesilaCodexMonitor.exe') -Destination (Join-Path $portable 'KesilaCodexMonitor.exe')
& $compiler /Qp "/DAppVersion=0.9.0" "/DPublishDirectory=$published" "/O$fixtureRoot" $wrapperPath
Assert-Condition ($LASTEXITCODE -eq 0) 'Fixture compilation failed.'
& $compiler /Qp "/DAppVersion=0.9.0-beta.2" "/DWindowsVersion=0.9.0.0" "/DPublishDirectory=$published" "/O$fixtureRoot" $wrapperPath
Assert-Condition ($LASTEXITCODE -eq 0) 'Prerelease fixture compilation failed.'
$interruptedWrapper = Join-Path $fixtureRoot 'Interrupted.iss'
$interruption = @'

procedure StopFixtureProcess(Status: Cardinal);
  external 'ExitProcess@kernel32.dll stdcall';

procedure InterruptFixtureInstall;
begin
  Log('Simulated abrupt interruption during fixture-only payload extraction.');
  StopFixtureProcess(4);
end;
'@
(Replace-Text $wrapper 'AfterInstall: RememberInstalledFile' 'AfterInstall: InterruptFixtureInstall') + $interruption |
    Set-Content -LiteralPath $interruptedWrapper -Encoding utf8
& $compiler /Qp "/Ffixture-interrupted" "/DAppVersion=0.9.0" "/DPublishDirectory=$published" "/O$fixtureRoot" $interruptedWrapper
Assert-Condition ($LASTEXITCODE -eq 0) 'Interruption fixture compilation failed.'

try {
    New-Item -Path $preferencesKey -Force | Out-Null
    New-Item -Path $startupKey -Force | Out-Null
    New-ItemProperty -LiteralPath $preferencesKey -Name 'Preferences' -Value $preferences | Out-Null
    New-ItemProperty -LiteralPath $startupKey -Name $runName -Value ('"{0}\KesilaCodexMonitor.exe" --startup' -f $portable) | Out-Null

    Set-HistoryVersion 99
    Invoke-Setup $setup 'future-history' 7 'tr'
    Assert-Condition (!(Test-Path -LiteralPath $shortcut)) 'Setup activated despite newer quota history.'
    Assert-Condition ((Get-Content -LiteralPath (Join-Path $fixtureRoot 'future-history.log') -Raw).Contains('kota geçmişi daha yeni')) 'Turkish compatibility error was missing.'

    $sourceDatabase = Join-Path $fixtureRoot 'uncheckpointed.sqlite3'
    py -3.12 -c 'import shutil,sqlite3,sys; source,target=sys.argv[1:]; db=sqlite3.connect(source); db.execute("PRAGMA user_version=1"); db.execute("PRAGMA journal_mode=WAL"); db.execute("PRAGMA user_version=99"); shutil.copyfile(source,target); shutil.copyfile(source+"-wal",target+"-wal"); db.close()' $sourceDatabase $database
    Assert-Condition ($LASTEXITCODE -eq 0) 'Could not create the uncheckpointed SQLite fixture.'
    Invoke-Setup $setup 'future-history-in-wal' 7
    Assert-Condition (!(Test-Path -LiteralPath $shortcut)) 'Setup activated despite the newer format in a committed WAL.'
    Remove-Item -LiteralPath "$database-wal"
    Set-HistoryVersion 1
    $historyHash = (Get-FileHash -LiteralPath $database).Hash

    $junctionTarget = New-Item -Path (Join-Path $fixtureRoot 'JunctionTarget') -ItemType Directory
    $junctionPath = Join-Path $fixtureRoot 'InstallJunction'
    $null = New-Item -Path $junctionPath -ItemType Junction -Target $junctionTarget.FullName
    Invoke-Setup $setup 'unsafe-install-path' 7 'en' @('/DIR="{0}"' -f $junctionPath)
    Assert-Condition (!(Test-Path -LiteralPath (Join-Path $junctionTarget.FullName 'Versions'))) 'Setup wrote through a junction.'
    Remove-Item -LiteralPath $junctionPath

    New-Item -Path $uninstallKey -Force | Out-Null
    New-ItemProperty -LiteralPath $uninstallKey -Name 'DisplayVersion' -Value '9.0.0-beta.1' | Out-Null
    Invoke-Setup $setup 'downgrade' 7
    Assert-Condition (!(Test-Path -LiteralPath $shortcut)) 'Setup activated despite a newer installed version.'
    Set-ItemProperty -LiteralPath $uninstallKey -Name 'DisplayVersion' -Value '0.9.0'
    Invoke-Setup $betaSetup 'stable-to-beta-downgrade' 7
    Set-ItemProperty -LiteralPath $uninstallKey -Name 'DisplayVersion' -Value '0.9.0-beta.10'
    Invoke-Setup $betaSetup 'prerelease-downgrade' 7
    Remove-Item -LiteralPath $uninstallKey

    Invoke-Setup $betaSetup 'install'
    $first = Current-Executable
    Assert-Condition ($first.StartsWith("$program\Versions\") -and (Test-Path -LiteralPath $first)) 'Initial payload or shortcut missing.'
    $entry = Get-ItemProperty -LiteralPath $uninstallKey
    Assert-Condition ($entry.Publisher -eq 'Kesila Studio' -and $entry.DisplayIcon -eq $first) 'Installed Apps publisher or icon path missing.'
    Assert-Condition ((Get-Item -LiteralPath $betaSetup).VersionInfo.CompanyName.TrimEnd() -eq 'Kesila Studio') 'Setup publisher metadata is missing.'
    Assert-Condition ((Get-ItemPropertyValue -LiteralPath $startupKey -Name $runName) -eq ('"{0}" --startup' -f $first)) 'Existing portable startup did not redirect to the installed payload.'
    Assert-DataPreserved
    $backup = Get-ChildItem -Directory -LiteralPath (Join-Path $data 'Upgrade backups') | Select-Object -First 1
    Assert-Condition ($null -ne $backup -and
        ((Get-FileHash -LiteralPath (Join-Path $backup.FullName 'quota-history.sqlite3')).Hash -eq $historyHash) -and
        (Test-Path -LiteralPath (Join-Path $backup.FullName 'preferences.reg'))) 'Upgrade backup was incomplete.'

    $lock = [IO.File]::Open($shortcut, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        Invoke-Setup $setup 'failed-activation' 8
    } finally {
        $lock.Dispose()
    }
    Assert-Condition ((Current-Executable) -eq $first -and (Test-Path -LiteralPath $first)) 'Failed activation did not retain the previous shortcut and payload.'
    Assert-Condition ((Get-ItemPropertyValue -LiteralPath $startupKey -Name $runName) -eq ('"{0}" --startup' -f $first)) 'Failed activation changed the prior startup command.'
    $entry = Get-ItemProperty -LiteralPath $uninstallKey
    Assert-Condition ($entry.DisplayIcon -eq $first -and $entry.DisplayVersion -eq '0.9.0-beta.2') 'Failed activation changed Installed Apps metadata.'

    Invoke-Setup $interruptedSetup 'interrupted' 4
    Assert-Condition ((Current-Executable) -eq $first -and (Test-Path -LiteralPath $first)) 'Interrupted setup disturbed the activated payload.'
    Assert-DataPreserved

    Invoke-Setup $setup 'upgrade'
    $second = Current-Executable
    Assert-Condition ($second -ne $first -and (Test-Path -LiteralPath $second) -and (Test-Path -LiteralPath $first)) 'Successful upgrade did not activate a new slot while preserving prior binaries.'
    Assert-DataPreserved
    $firstSlot = Split-Path -Parent $first
    $secondSlot = Split-Path -Parent $second
    Assert-Condition ((Test-Path -LiteralPath (Join-Path $firstSlot '.kesila-payload-v1')) -and
        (Test-Path -LiteralPath (Join-Path $secondSlot '.kesila-payload-v1'))) 'Activated slot inventory is missing.'
    $unmanaged = Join-Path $firstSlot 'user-added.txt'
    Set-Content -LiteralPath $unmanaged -Value 'Preserve this unmanaged fixture file.'
    $legacy = New-Item -Path (Join-Path $program 'Versions/legacy') -ItemType Directory
    $legacyExe = Join-Path $legacy.FullName 'KesilaCodexMonitor.exe'
    Copy-Item -LiteralPath $first -Destination $legacyExe
    $lock = [IO.File]::Open($first, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
    try {
        Invoke-Setup $setup 'not-retiring-busy-payload'
        Assert-Condition (Test-Path -LiteralPath $first) 'Cleanup removed a busy payload.'
    } finally {
        $lock.Dispose()
    }
    $third = Current-Executable
    Invoke-Setup $setup 'retiring-older-payloads'
    $fourth = Current-Executable
    Assert-Condition ((Test-Path -LiteralPath $fourth) -and (Test-Path -LiteralPath $third) -and
        !(Test-Path -LiteralPath $first) -and !(Test-Path -LiteralPath $second)) 'Cleanup did not retain the active and immediately previous payloads.'
    Assert-Condition ((Test-Path -LiteralPath $unmanaged) -and (Test-Path -LiteralPath $legacyExe)) 'Cleanup removed unmanaged files.'
    Assert-DataPreserved

    $uninstaller = Get-ChildItem -File -LiteralPath $program -Filter 'unins*.exe' | Select-Object -First 1
    Invoke-Setup $uninstaller.FullName 'uninstall'
    Assert-Condition (!(Test-Path -LiteralPath $shortcut) -and !(Test-Path -LiteralPath $first) -and !(Test-Path -LiteralPath $second)) 'Uninstall left a shortcut or tracked program files.'
    Assert-Condition ((Get-ItemProperty -LiteralPath $startupKey).PSObject.Properties.Name -notcontains $runName) 'Uninstall left an installed startup command.'
    Assert-DataPreserved
    Assert-Condition (Test-Path -LiteralPath $backup.FullName) 'Default uninstall removed an upgrade backup.'

    Invoke-Setup $setup 'reinstall'
    Assert-Condition (Test-Path -LiteralPath (Current-Executable)) 'Reinstall did not activate a payload.'
    Assert-DataPreserved
    $uninstaller = Get-ChildItem -File -LiteralPath $program -Filter 'unins*.exe' | Select-Object -First 1
    Invoke-Setup $uninstaller.FullName 'fixture-cleanup'
    'Installer lifecycle passed compatibility checks, backup, failed activation, upgrade, uninstall retention, and reinstall.'
} finally {
    if (Test-Path -LiteralPath "HKCU:\$registry") { Remove-Item -LiteralPath "HKCU:\$registry" -Recurse -Force }
    if (Test-Path -LiteralPath $uninstallKey) { Remove-Item -LiteralPath $uninstallKey }
}
