# Release checklist

## v1.0.0-rc.1 assessment

| Severity | Finding | Release action |
| --- | --- | --- |
| Critical | No known unresolved issue in the reviewed code and fixtures. | Continue Windows acceptance and review any new findings before promotion. |
| High | Windows runner changed byte-sensitive Fontshare license content during checkout. | Fixed checkout attributes and verified the hosted rebuild. Keep the pinned digest unchanged. |
| High | The unpackaged payload contains a standalone Satoshi TTF. | Confirm desktop packaging rights with ITF or ship a verified compliant embedding before external binary distribution. |
| High | Publisher signing and direct HTTPS feed are unconfigured. | Decide signing and hosting, validate trust from a reference client, then approve activation. |
| Medium | Malformed escaped text could interrupt the Codex session. | Fixed parser handling and added regression coverage. |
| Medium | Tagged drafts, the actual production update path, and edge-case Windows hardware and accessibility remain unverified. | Keep the candidate label and record evidence in the compatibility guide. |
| Low | A failed backup can retain a partial folder, and malformed local diagnostic text can fail an export. | Preserve the original data and record the residual behavior for follow-up. |

- [x] Reproduce the checkout failure, preserve the upstream bytes, and rebuild on hosted Windows.
- [x] Audit locked app dependencies online and verify the protocol and signed-update fixtures.
- [ ] Record final candidate packaging, upgrade, portable execution, and performance evidence.
- [ ] Review public font delivery and secure publisher signing. Confirm the project license. MIT is a proposed option subject to owner approval and third-party terms.
- [ ] Validate a direct HTTPS feed using the actual installer bytes, and review an unpublished draft after binary distribution is approved.

## Historical v0.9.0 checks

### Candidate build

- [x] Confirm the app, installer and notes agree on v0.9.0. The intended local tag is `v0.9.0`.
- [x] Run the repository privacy scan and review the demo screenshots. The local scan found no indicators in the candidate source and documentation.
- [x] Restore locked dependencies with NuGet audit covering direct and transitive packages. A separate online restore completed without advisory warnings.
- [x] Run application suites and isolated Windows installer fixtures. Verify Setup, ZIP, CycloneDX SBOM, checksum list and third-party notice collection.
- [x] Verify the published ZIP against the checksum list and confirm installed executables match the published payload.

### Windows acceptance

- [x] Record Windows 11 26H2 results in the [compatibility guide](COMPATIBILITY.md) with installed, fixture, historical and unverified evidence.
- [x] Confirm the real v0.8.0 upgrade and data preservation. Exercise fresh install, rollback, interrupted setup, uninstall and reinstall in isolated Windows fixtures. Exercise destructive cleanup only on throwaway data.
- [ ] Check live Codex, both hosted indicators, tray fallback, accessibility, localization, and maintenance startup. Preserve any previous Windows settings or user data used during testing.
- [x] Capture a sustained dual-taskbar profile with process memory, CPU, handles, threads, reconciliation and child lifetime. [Performance report](PERFORMANCE.md)
- [x] Review the [security audit](SECURITY_AUDIT.md) and open compatibility checks. **Go for the local v0.9.0 candidate. No-Go for public v1.0.0 production distribution** pending trusted signing, direct HTTPS update validation, hosted release verification and the owner’s publication approval.

## Production release gates

- [ ] Owner approves external repository visibility and publication. Obtain approval separately for paid services, certificate purchase and production feed activation.
- [ ] Review Inno Setup production licensing requirements, notice files, and bundled font rights.
- [ ] Select a publisher identity and protected signing service or certificate. Timestamp and verify Authenticode signatures. Sign final update metadata only after the installer bytes are fixed.
- [ ] Serve release manifests, detached signatures and immutable installers at testable direct HTTPS URLs. Exercise wrong-signature, HTTP-redirect, corruption, downgrade and rollback scenarios before enabling a production feed.
- [ ] Review a draft release and validate artifacts obtained through the intended public path before publication. Document the manual update procedure and retain a tested rollback release.
