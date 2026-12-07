# Distribution

## Install and remove

The x64 installer supports Windows 11 build 26100 or later and runs with standard user privileges. It registers Kesila Codex Monitor in Installed Apps and adds a Start menu shortcut. The application lives below `%LOCALAPPDATA%\Programs\Kesila Codex Monitor\Versions`. Setup offers Windows startup and launch after setup. The startup choice defaults to keeping the current preference. Settings can change it after installation.

For an upgrade, Setup asks a running v0.7.0 or later monitor to close gracefully. Finish any open file picker or settings confirmation and retry if it declines. To upgrade a running v0.6.0 portable copy, use its **Exit monitor** command before retrying. Once it holds the single-instance guard, Setup backs up existing preferences and the SQLite database with any companion files into the per-user data directory. It stages a new payload and switches the Start menu shortcut at activation. If that switch fails, Setup retains the previous payload, startup command and shortcut. Setup blocks replacing a newer installed version or opening an unsupported newer database schema.

After successful activation, v0.9.0 and later installers record the application files they installed. Subsequent upgrades attempt to retire older inventoried files, preserving the active version, prior rollback targets, startup targets, and busy payloads. Legacy, interrupted, uncataloged, and user-added files remain outside this automatic cleanup.

Use **Settings → Apps → Installed apps → Kesila Codex Monitor → Uninstall** to remove the installed copy and its startup entry when owned by the installation. Settings, history, notification deduplication and upgrade backups are kept by default. Interactive removal offers a separate, explicit confirmation to delete local data. Silent removal preserves data. Clearing active history can leave history in upgrade backups. Use the extracted portable ZIP independently of Setup. It shares the regular per-user settings and database, so close the installed monitor before opening it.

The Storage page shows the active history and diagnostic log sizes, space used by upgrade backups and staged updates, and the installed payload count. Cleaning upgrade backups requires confirmation and preserves the newest two recognized backups and those from the last 30 days. Staged update cleanup considers recognized inactive stages older than 30 days. It also runs before a new download. Diagnostic logs rotate at 512 KiB and retain one previous file.

## Release channels and trust

**Settings → Updates** shows the current version, selected channel, last check, and available release details. Automatic checks default to off and are scheduled daily only when the selected channel has trusted production configuration. Checks and downloads occur in the background. Installation starts only when the user selects **Install update**. Users can postpone offers for 24 hours, skip a version in the current channel, or cancel an in-progress download.

The stable channel accepts stable releases. The beta channel can offer prereleases or final releases published to its own feed. Each feed accepts its own signed channel and offers only semantic-version upgrades. The client requires a configured RSA public key and a detached RSA/SHA-256 signature in Base64 over the exact UTF-8 manifest bytes. The signed manifest binds the channel, semantic version, expected Windows x64 installer filename, byte length, SHA-256 and HTTPS URL. Downloads are staged separately and validated before and immediately at execution. Hosts must serve complete, direct HTTPS URLs without redirects. Configure a normal releases page for manual navigation if hosted assets redirect.

The local v1.0.0-rc.1 candidate uses manual distribution without a production feed or release trust key. Obtain the installer, ZIP and checksum list through the intended distribution channel. A matching hash confirms the file matches the checksum list. Establish the provenance of that list separately. Windows can identify a publisher from a trusted Authenticode signature, while the updater verifies a detached release signature against its embedded public key.

Setup offers English and Turkish. The installer, Start menu and Installed Apps entries use the Kesila mark and Kesila Studio publisher metadata. The local executable and installer are unsigned. See the [security model](SECURITY.md) for installer and update trust boundaries.

Interrupted downloads leave the installed version in place. Restart the check to try again. If Setup fails before activating the new payload, the existing installation remains active. Keep the upgrade backup if a future release changes the history schema. Restoring one replaces the corresponding local data and should be done with the monitor closed, using binaries that support that database schema.

## Production hosting and signing

| Distribution path | Suitability |
| --- | --- |
| Local delivery or an approved GitHub Releases page | Users can manually obtain the installer, portable ZIP and checksums. A browser can handle redirects. |
| HTTPS static origin on a controlled domain | Suitable for the updater if each exact URL returns a direct `200 OK` with unchanged bytes and identity content encoding. Keep each versioned installer immutable. |
| Object storage with a production custom domain | Suitable after testing direct HTTPS, object permissions, caching and byte-for-byte delivery. Cloudflare R2 custom domains are one option to evaluate. |

The updater rejects redirects, encoded content and non-`200` responses. GitHub documents that its binary asset API may return a redirect, and the numeric asset URL lacks the expected installer filename. Use the release page for manual downloads if it is later approved. Verify the chosen HTTPS origin from a separate client. Check the versioned installer's filename, hash and size against each signed manifest. Serve installer bytes before switching feed metadata, avoid transformations at the CDN, and keep manifest and signature cache rules coordinated. A temporary metadata mismatch fails closed. [GitHub release asset responses](https://docs.github.com/en/rest/releases/assets#get-a-release-asset) · [Cloudflare custom domains for public buckets](https://developers.cloudflare.com/r2/buckets/public-buckets/#connect-a-bucket-to-a-custom-domain)

For external Windows distribution, select a certificate that chains to a trusted code-signing provider or a managed service such as Microsoft Artifact Signing. Sign the app executable and final installer with SHA-256 and an RFC 3161 timestamp, then check the chain, timestamp, expected publisher and actual device policy. Keep signing material off developer machines and out of Git as appropriate to the chosen service. The existing PowerShell path uses a Windows certificate-store thumbprint. A managed signing service may need different automation and separate approval. [Windows code-signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) · [Verify a signed file with SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/using-signtool-to-sign-a-file)

Create the detached update manifest only after Authenticode signing fixes the installer bytes. Treat the private RSA release key as a separate trust role. Keep feed credentials server-side. Validate both a successful install and the rejection of invalid responses using the actual production topology before shipping a client with trust configured.

## Build and release

Use PowerShell 7 on Windows x64, the exact SDK from `global.json`, and Inno Setup 6.7.4. The bundled .NET runtime comes from the pinned SDK and package resolution uses NuGet lock files. The first build retrieves and verifies Satoshi from its publisher. ZIP entries use stable ordering and timestamps. Native toolchain and signing metadata may vary between machines. [Official Satoshi distribution](https://www.fontshare.com/fonts/satoshi) · [Embedded font terms](licenses/Satoshi-FFL.txt)

```powershell
$compiler = ./build/Get-InnoSetup.ps1 -Destination '.validation/inno'
./build/Build-Release.ps1 -CompilerPath $compiler
```

The build runs settings, history, Codex protocol and update checks. It verifies the generated Windows x64 Setup executable, portable ZIP, SHA-256 list, and CycloneDX SBOM before returning the artifact paths. Runtime and dependency notices are included in the payload. The source repository's `RELEASE_CHECKLIST.md` lists build and publication gates.

Inno Setup 6.7.4 provides a standard-user installer, Installed Apps registration and a scriptable upgrade path. Its base license permits commercial use. The publisher requests commercial users meeting its stated criteria purchase licenses for production, including concurrent CI compiler use. Local evaluation artifacts were produced under the base license. [Inno Setup license](https://jrsoftware.org/files/is/license.txt) · [Commercial licensing](https://jrsoftware.org/inno-setup/purchase) · [Purchase terms](https://jrsoftware.org/inno-setup/purchase/terms)

The project declares the release version. A tagged CI run requires an exact match between the tag and the project version. Local fixtures can pass `-Version` explicitly to test other semantic versions. Branch and pull request validation runs publish test logs, a notice index, the checklist of hashes, and the SBOM. Binary transfer to a draft requires an explicitly dispatched run on a matching tag. Approve public binary distribution before dispatching because the repository's Actions artifacts may be accessible to readers.

The draft job verifies downloaded artifacts again, checks the tag through GitHub's API, creates an unpublished release, and verifies the uploaded asset sizes and digests. If an upload fails, inspect the partial unpublished draft before retrying. Leave draft dispatch pending until the font packaging review is clear. [Windows workflow](.github/workflows/windows-release.yml) · [Third-party notices](THIRD_PARTY_NOTICES.md)

For a production feed, pass `-StableManifest` and `-StableSignature` and, if offering a beta feed, `-BetaManifest` and `-BetaSignature`. Supply the Base64 DER SubjectPublicKeyInfo with `-ReleasePublicKey` and a manual HTTPS releases URL with `-ManualDownload`. Clients require an app release that trusts the key before the corresponding feed can be enabled. Rotate keys by first distributing a build with the new trust configuration through a channel users already trust.

For publisher signing, pass `-CertificateThumbprint` and, if required, `-SignToolPath`. The build uses a Windows certificate-store key and RFC 3161 timestamping to sign and verify the application and installer. Sign the final installer before generating its detached manifest or checksum. Use `build/New-UpdateManifest.ps1` with a release signing certificate in the Windows certificate store. Place public feed files at their configured HTTPS endpoints. Keep signing private keys in a protected signing environment.

A local Git repository is prepared on `main` without a configured remote. The workflow in `.github/workflows/windows-release.yml` runs the repository privacy scan, builds, and tests. A manual workflow dispatch can attach its four expected artifacts, and an explicit tag dispatch can create an unpublished draft through the `release-drafts` environment. Configure required reviewers before using that environment. Hosted execution, external publication, certificate acquisition and paid hosting await approval.
