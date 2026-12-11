# Development policy
- Complete code changes and regression tests before CI; never run workflows for intermediate commits.
- Audit correctness and concurrency, security/privacy, then packaging and documentation. Record remaining manual checks separately. Log recoverable cache and audio cleanup failures without leaking paths, transcript text or credentials.
- Never claim tests ran unless observed. Do not publish a release until the same artifact has passed checks.
- No implicit network operations on query typing, automatic inclusion of paid fallback (explicitly configured personal-key chain entries are allowed), credential logging, model installation or background service installation.
- Preserve the last successful transcript on failed refresh. Never truncate copied text silently.
- Keep host-specific UI separate from provider adapters and storage; use native Flow theme resources.
- Public README is product documentation, not a development log.

- Validate the PR merge tree only once: build the solution, run test binaries without rebuilding, publish without rebuilding, and compare the packaged DLLs to the tested binaries. Master and tag events must never rerun builds or tests. Publish the exact successful PR artifact after validating its Git tree, PR/run identity, manifest and hashes; fail closed if the artifact cannot be proven. Do not bypass production paths in tests.
