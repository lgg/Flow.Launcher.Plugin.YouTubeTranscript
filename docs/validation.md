# Release validation

## Automated gates

- Core: URL parsing, provider request/response fixtures, Unicode, limits, cancellation, atomic cache, case-sensitive filenames, legacy migration, index recovery, locked index and export handling, deletion
- Host: DPAPI, provider tabs, mode-specific visibility, default and saved provider selection, required-key validation, stale settings panel protection, bounded settings persistence, theme resources, query-independent background work, duplicate requests, stale refresh/delete guards and history after restart and recovery from damaged settings
- Packaging: manifest and both DLL versions, required files, ZIP extraction, host SDK exclusion and SHA-256 verification
- CI publishes a normal release only after a successful master build

## Manual acceptance

- Install the release in Flow Launcher on Windows 10/11; check both themes, clipboard, export, refresh/delete and restart
- Test hosted providers with personal keys and authorized content; check missing captions and quota failures
- Test an existing local URL service and speech endpoint with trusted audio tools; verify cancellation and cleanup
- TubeTranscript.com: compare one native request against the browser result. The request and response contract is captured; independent live access is not yet verified

Automated tests use synthetic fixtures without external requests. Passing CI does not establish real third-party availability.
