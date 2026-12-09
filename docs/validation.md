# Release gates

## Static reviews
Initial source review identified and addressed: provider job ID validation, native endpoint reference qualification, full-text export, cleanup of exported files, and waiting for cancelled audio processes. These are source-level changes, not executed tests.

## Remaining release gates
1. Code audit: no query-triggered network, explicit dispatch, per-ID deduplication, bounded concurrency, cancellation independent of search and stale-query protection. Verify all UI actions with host tests.
2. Security audit: provider-specific credentials, redirects disabled, no secrets/logged response bodies, endpoint and URL validation, bounded I/O, safe audio extraction. Test cancellation and process-tree cleanup under failure.
3. Persistence audit: atomic replacement, previous result preserved, history restored, corruption recovery, full Unicode clipboard and no silent truncation. Optimize startup for large histories; verify simultaneous actions and cache cleanup.
4. Packaging audit: root manifest/DLL/icon, correct host SDK exclusion, version consistency, ZIP checksum, native themes, Windows 10 and 11 smoke tests. Confirm provider contracts with live keys separately.
5. Run CI only after code and audits complete; release only the tested archive.

The current branch is not release-ready. No tests have been executed yet.

Provider scope was narrowed to the five requested services. Verify official YTTranscript.ai request/response fixtures and the local URL-to-text contract. Tactiq and TubeTranscript.com remain unavailable until their permission/contract gates are met; do not treat them as working integrations.
