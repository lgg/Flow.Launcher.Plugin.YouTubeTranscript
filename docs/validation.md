# Release validation

## Source review
- API contracts: exact video identity, HTTP status, credentials, response limits and redirects; local URL and audio API separated.
- Cache: atomic authoritative record, repairable metadata index, serialized writes/export/delete, refresh and Unicode tests.
- Host: explicit actions, job deduplication, query-independent cancellation, no stale copy after a later selection, dispatcher-bound notifications, native theme resources.
- Packaging: manifest, DLL and icon validation, SDK runtime excluded, release assets and SHA-256 verified locally in the workflow.

## Automated checks
Core fixture tests and Windows host tests run before the release package is published. CI intentionally skips draft PR updates; mark ready only after code review. A failed build blocks release publication. The release is marked pre-release until live provider and physical Windows acceptance.

## Manual acceptance
- Verify live official provider requests with personal keys and authorized content; quota and absent-caption errors.
- Connect to an existing local URL service and speech endpoint with user-installed audio tools, cancel a real job, and verify cleanup.
- Install the ZIP via Flow Launcher on Windows 10 and Windows 11; inspect both themes, long text clipboard, close/reopen launcher and restart with a saved cache.
- TubeTranscript.com: verify one native request on a short authorized video, compare to browser text, check quota/error responses. Experimental until this passes.

No test execution is claimed until CI reports a result.

## Post-release source audit
Stale refresh actions now bind to the exact cached revision; provider results must match the requested ID; malformed cached entries are removed from the in-memory history on read failure; cancelled writes preserve exports until the commit boundary; gzip/deflate/Brotli and invalid UTF-8 handling added; settings validate credentials and local endpoint defaults; audio extraction excludes live/upcoming streams. Regression fixtures added. This audit is source-level until the new CI run succeeds. TubeTranscript request and actual response captured; experimental adapter and synthetic regression fixtures added. Native service access still requires manual acceptance.
