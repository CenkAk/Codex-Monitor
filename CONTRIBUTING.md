# Contributing

Kesila Codex Monitor is a Windows 11 x64 application. The release candidate keeps Codex as the sole live provider. Focus changes on regression fixes, narrowly scoped maintenance, and dependable release checks.

## Local checks

Use PowerShell 7 and the SDK in `global.json`. Build using the pinned Inno Setup compiler. These commands work without a configured Git remote. Run the privacy scan on a clean checkout before building. The scan rejects generated and private files it finds in the checkout. If your working copy already contains local artifacts, pass a reviewed list of repository-relative publication paths to `./build/Test-RepositoryPrivacy.ps1 -CandidatePath $candidatePaths`.

```powershell
./build/Test-RepositoryPrivacy.ps1
$compiler = ./build/Get-InnoSetup.ps1 -Destination '.validation/inno'
./build/Build-Release.ps1 -CompilerPath $compiler -OutputDirectory 'artifacts/candidate'
./installer/Test-MaintenancePipe.ps1 -CompilerPath $compiler -WorkDirectory '.validation/pipe'
./installer/Test-Lifecycle.ps1 -CompilerPath $compiler -WorkDirectory '.validation/lifecycle'
```

Use synthetic settings, demo accounts or demo-mode visuals in tests and screenshots. Record the Windows edition, build, display arrangement, scaling, and test method for platform claims. Keep live quotas, diagnostic reports, private backups, registry exports, certificates and signing material outside version control. The local scan catches common patterns and forbidden artifact types. Review each diff separately. Never send live user data through a public issue.

Report suspected vulnerabilities privately as described in [Security](SECURITY.md). Follow the [release checklist](RELEASE_CHECKLIST.md) before proposing a distribution change. The project's publishing and licensing choices belong to its owner.
