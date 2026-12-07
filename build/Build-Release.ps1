[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$CompilerPath,
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(?:(?:0|[1-9][0-9]*|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9A-Za-z-]*[A-Za-z-][0-9A-Za-z-]*))*))?$')]
    [string]$Version,
    [switch]$SkipInstaller,
    [switch]$SkipTests,
    [string]$CertificateThumbprint,
    [string]$SignToolPath,
    [string]$StableManifest,
    [string]$StableSignature,
    [string]$BetaManifest,
    [string]$BetaSignature,
    [string]$ManualDownload,
    [string]$ReleasePublicKey
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts' }
    $out = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
    $project = Join-Path $root 'src/Kesila.Monitor/Kesila.Monitor.csproj'
    if (!$Version) { $Version = ([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version }
    $name = "Kesila-Codex-Monitor-v$version-win-x64"
    $payload = Join-Path $out $name
    if (Test-Path -LiteralPath $payload) { throw 'Choose a clean output folder so an older payload cannot be mixed into this release.' }
    $work = Join-Path $out ('_build/' + [guid]::NewGuid().ToString('N'))
    $properties = @('-p:ContinuousIntegrationBuild=true', "-p:Version=$Version", '-m:1')
    foreach ($configuration in @{
        KesilaStableManifest = $StableManifest; KesilaStableSignature = $StableSignature
        KesilaBetaManifest = $BetaManifest; KesilaBetaSignature = $BetaSignature
        KesilaManualDownload = $ManualDownload; KesilaReleasePublicKey = $ReleasePublicKey
    }.GetEnumerator()) {
        if ($configuration.Value) { $properties += "-p:$($configuration.Key)=$($configuration.Value)" }
    }
    function Invoke-DotNet([string[]]$Arguments) {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed with code $LASTEXITCODE." }
    }
    function Sign-Artifact([string]$Path) {
        if (!$CertificateThumbprint) { return }
        if ($CertificateThumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Expected a certificate-store thumbprint.' }
        $tool = $SignToolPath
        if (!$tool) { $tool = (Get-Command signtool.exe -ErrorAction Stop).Source }
        & $tool sign /sha1 $CertificateThumbprint /fd SHA256 /tr https://timestamp.digicert.com /td SHA256 $Path
        if ($LASTEXITCODE -ne 0 -or (Get-AuthenticodeSignature -LiteralPath $Path).Status -ne 'Valid') {
            throw 'Authenticode signing or trust verification failed.'
        }
    }

    & (Join-Path $PSScriptRoot 'Get-Satoshi.ps1')
    if (!$SkipTests) {
        foreach ($test in 'SettingsChecks','HistoryChecks','ProtocolChecks','UpdateChecks') {
            $testProject = Join-Path $root "tests/$test/$test.csproj"
            $testWork = Join-Path $work $test
            Invoke-DotNet @('restore', $testProject, '--locked-mode', "-p:ArtifactsPath=$testWork")
            Invoke-DotNet @('run', '--project', $testProject, '-c', 'Release', '--no-restore', '--artifacts-path', $testWork)
        }
    }
    $appWork = Join-Path $work 'app'
    Invoke-DotNet (@('restore', $project, '--locked-mode', "-p:ArtifactsPath=$appWork") + $properties)
    Invoke-DotNet (@('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', '--no-restore', '--artifacts-path', $appWork, '-o', $payload) + $properties)
    Sign-Artifact (Join-Path $payload 'KesilaCodexMonitor.exe')

    $assetsPath = Join-Path $appWork 'obj/Kesila.Monitor/project.assets.json'
    $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json -AsHashtable
    $packageRoot = $assets.packageFolders.Keys | Select-Object -First 1
    function Resolve-PackagePath([string]$Id) {
        $resolved = @($assets.libraries.Keys | Where-Object { ($_ -split '/', 2)[0] -eq $Id })
        if ($resolved.Count -ne 1) { throw "The publish assets must resolve exactly one $Id package." }
        $resolved[0].ToLowerInvariant()
    }
    $windowsRuntimePath = Resolve-PackagePath 'Microsoft.WindowsAppSDK.Runtime'
    $runtime = (Get-Content -Raw -LiteralPath (Join-Path $payload 'KesilaCodexMonitor.runtimeconfig.json') | ConvertFrom-Json).runtimeOptions.includedFrameworks[0].version
    $notices = Join-Path $payload 'licenses'
    New-Item -ItemType Directory -Path $notices -Force | Out-Null
    $noticeSources = @{
        'dotnet-license.txt' = "microsoft.netcore.app.runtime.win-x64/$runtime/LICENSE.TXT"
        'dotnet-notices.txt' = "microsoft.netcore.app.runtime.win-x64/$runtime/THIRD-PARTY-NOTICES.TXT"
        'windows-app-sdk-license.txt' = "$windowsRuntimePath/license.txt"
        'windows-app-sdk-notices.txt' = "$windowsRuntimePath/NOTICE.txt"
    }
    foreach ($notice in $noticeSources.GetEnumerator()) {
        Copy-Item -LiteralPath (Join-Path $packageRoot $notice.Value) -Destination (Join-Path $notices $notice.Key)
    }
    $noticeHashes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($existing in Get-ChildItem -LiteralPath $notices -File) {
        [void]$noticeHashes.Add((Get-FileHash -LiteralPath $existing.FullName).Hash)
    }
    $noticedPackages = $assets.libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } | Sort-Object Key
    foreach ($package in $noticedPackages) {
        $packageDirectory = @($assets.packageFolders.Keys | ForEach-Object {
            Join-Path $_ $package.Value.path
        } | Where-Object { Test-Path -LiteralPath $_ -PathType Container }) | Select-Object -First 1
        if (!$packageDirectory) { throw 'A restored package directory could not be located for notice review.' }
        $noticeFiles = Get-ChildItem -LiteralPath $packageDirectory -File |
            Where-Object Name -Match '^(?:license|notice|third[-_ ]?party[-_ ]?notices?)\.(?:txt|md|html)$' | Sort-Object Name
        foreach ($notice in $noticeFiles) {
            if (!$noticeHashes.Add((Get-FileHash -LiteralPath $notice.FullName).Hash)) { continue }
            $id = ($package.Key -split '/', 2)[0].ToLowerInvariant()
            $noticeFileName = $notice.Name.ToLowerInvariant()
            Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $notices "$id-$noticeFileName")
        }
    }
    foreach ($document in 'USER_GUIDE.md', 'PRIVACY.md', 'SECURITY.md', 'DISTRIBUTION.md', 'THIRD_PARTY_NOTICES.md') {
        Copy-Item -LiteralPath (Join-Path $root $document) -Destination $payload
    }
    foreach ($document in 'COMPATIBILITY.md', 'RELEASE_NOTES.md') {
        $source = Join-Path $root $document
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination $payload
        }
    }
    @("Kesila Codex Monitor v$version for Windows 11 x64",
        'Keep the extracted files together. Launch KesilaCodexMonitor.exe from File Explorer.',
        'Settings > Updates shows the release channel and verification availability for this build.',
        'See THIRD_PARTY_NOTICES.md and the licenses directory for third-party terms.') |
        Set-Content -LiteralPath (Join-Path $payload 'README.txt') -Encoding utf8

    $components = @($assets.libraries.GetEnumerator() | Where-Object { $_.Value.type -eq 'package' } |
        Sort-Object Key | ForEach-Object {
            $id, $resolvedVersion = $_.Key.Split('/', 2)
            @{ type='library'; name=$id; version=$resolvedVersion; purl="pkg:nuget/$id@$resolvedVersion" }
        })
    if (!($components | Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64')) {
        $components += @{ type='framework'; name='Microsoft.NETCore.App.Runtime.win-x64'; version=$runtime; purl="pkg:nuget/Microsoft.NETCore.App.Runtime.win-x64@$runtime" }
    }
    $components += @{ type='data'; name='Satoshi Variable'; description='Unmodified Indian Type Foundry font. Pinned source digest in build/Get-Satoshi.ps1.' }
    $sbom = Join-Path $out "$name.sbom.json"
    @{ '$schema'='http://cyclonedx.org/schema/bom-1.6.schema.json'; bomFormat='CycloneDX'; specVersion='1.6'; version=1
        metadata=@{ component=@{ type='application'; name='Kesila Codex Monitor'; version=$version } }; components=$components } |
        ConvertTo-Json -Depth 9 | Set-Content -LiteralPath $sbom -Encoding utf8

    $archivePath = Join-Path $out "$name.zip"
    if (Test-Path -LiteralPath $archivePath) { throw 'The destination ZIP already exists.' }
    $zip = [IO.Compression.ZipFile]::Open($archivePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse |
            Where-Object Extension -ne '.pdb' | Sort-Object FullName) {
            $relative = [IO.Path]::GetRelativePath($payload, $file.FullName).Replace('\', '/')
            $entry = $zip.CreateEntry("$name/$relative", [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $source = $file.OpenRead()
            try {
                $destination = $entry.Open()
                try { $source.CopyTo($destination) }
                finally { $destination.Dispose() }
            } finally { $source.Dispose() }
        }
    } finally { $zip.Dispose() }

    $releaseFiles = @($archivePath, $sbom)
    if (!$SkipInstaller) {
        $setup = & (Join-Path $root 'installer/Build-Installer.ps1') -PublishDirectory $payload -OutputDirectory $out -CompilerPath $CompilerPath -AppVersion $version
        $setupPath = Join-Path $out "$name-Setup.exe"
        if (!(Test-Path -LiteralPath $setupPath -PathType Leaf)) { throw 'Setup output is missing.' }
        Sign-Artifact $setupPath
        $releaseFiles += $setupPath
    }
    $releaseFiles | Sort-Object | ForEach-Object {
        $hash = (Get-FileHash -LiteralPath $_).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($_))"
    } | Set-Content -LiteralPath (Join-Path $out "$name.sha256") -Encoding ascii
    & (Join-Path $PSScriptRoot 'Test-ReleaseArtifacts.ps1') -OutputDirectory $out -Version $version -SkipInstaller:$SkipInstaller
    Get-Item -LiteralPath $releaseFiles
} finally { Pop-Location }
