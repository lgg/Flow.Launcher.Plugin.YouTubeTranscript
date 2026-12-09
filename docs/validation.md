# Release gates
1. Code audit: no query-triggered network, explicit dispatch, per-ID deduplication, bounded concurrency, cancellation independent of search and stale-query protection.
2. Security audit: provider-specific credentials, redirects disabled, no secrets/logged response bodies, endpoint and URL validation, bounded I/O, safe audio extraction.
3. Persistence audit: atomic replacement, previous result preserved, history restored, corruption recovery, full Unicode clipboard and no silent truncation.
4. Packaging audit: root manifest/DLL/icon, correct host SDK exclusion, version consistency, ZIP checksum, native themes, Windows 10 and 11 smoke tests.
5. Run CI only after code and audits complete; release only the tested archive.
