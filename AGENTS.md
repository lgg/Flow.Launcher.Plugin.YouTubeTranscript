# Development policy
- Complete code changes and regression tests before CI; never run workflows for intermediate commits.
- Audit correctness and concurrency, security/privacy, then packaging and documentation. Record remaining manual checks separately.
- Never claim tests ran unless observed. Do not publish a release until the same artifact has passed checks.
- No implicit network operations on query typing, automatic paid fallback, credential logging, model installation or background service installation.
- Preserve the last successful transcript on failed refresh. Never truncate copied text silently.
- Keep host-specific UI separate from provider adapters and storage; use native Flow theme resources.
- Public README is product documentation, not a development log.
