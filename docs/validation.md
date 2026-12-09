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
- TubeTranscript.com remains outside the installable provider list until issue #2 establishes an integration contract.

No test execution is claimed until CI reports a result.
