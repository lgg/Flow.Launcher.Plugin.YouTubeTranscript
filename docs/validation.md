# Release validation

## Automated gates

- Core: URL parsing, provider request/response fixtures, timestamp variants and legacy Markdown recovery, Unicode and clipboard-safe text, limits, cancellation, atomic cache, case-sensitive filenames, legacy migration and recovery of damaged or locked destinations, index recovery, locked index and export handling, idempotent deletion before cache creation
- Host: DPAPI, provider tabs, mode-specific visibility, default and saved provider selection, required-key validation, explicit optional-key reset, stale settings panel protection, bounded settings persistence and inaccessible-file handling, rendered light/dark controls, popup palettes and geometry under conflicting host toggle styles, viewer routing and fallback, off-dispatcher STA clipboard writes, actual cached result actions with transient Windows sharing contention, ownerless host-dispatcher temporary editor, external editor arguments, timed action availability, bounded acquisition retries, latest-copy ordering, query-independent background work, non-blocking cancellation, duplicate requests, clearing first-attempt failures, stale refresh/delete guards, including repeated identical provider failures and history after restart and recovery from damaged settings
- Packaging: manifest and both DLL versions, required files, ZIP extraction, host SDK exclusion and SHA-256 verification
- CI builds all projects once for the PR merge tree, executes both regression suites with `--no-build --no-restore`, publishes without compilation, compares the packaged DLL hashes with the actual test binaries, and uploads a tree-bound ZIP with provenance and SHA-256.
- The master workflow never builds or runs tests. It selects a successful same-repository merged PR run with an artifact for the exact master Git tree, checks its provenance, ZIP contents and SHA-256, then publishes those exact bytes. A missing/mismatched/expired artifact fails closed. Unchanged versions do not publish; release retries only execute the publication workflow. Tags do not trigger CI.
- Release script regression tests cover merged PR/run identity, provenance mismatch and damaged checksum. A changed merge tree must be validated in a new PR run before publication.

## Build from source

Windows with .NET 9 SDK (9.0.200 or newer feature band) and Python 3:

```powershell
python -m unittest discover -s scripts -p "test_*.py"
dotnet build YouTubeTranscript.slnx -c Release
dotnet run --project tests/Core.Tests/Core.Tests.csproj -c Release --no-build --no-restore
dotnet run --project tests/Host.Tests/Host.Tests.csproj -c Release --no-build --no-restore
dotnet publish src/Plugin/Flow.Launcher.Plugin.YouTubeTranscript.csproj -c Release --no-build --no-restore -o package
```

The current Flow Launcher 2.1.4 plugin SDK targets .NET 9. Microsoft ended .NET 9 support on 2026-11-10; retain host compatibility until Flow Launcher moves to a supported runtime. ProtectedData uses the final 9.0 servicing release. GitHub Actions are pinned to reviewed stable commits, and artifact upload uses compression level zero because the release ZIP is already compressed.

## Optional manual smoke checklist

The maintainer tests independently and reports reproducible regressions as focused issues; no standing manual-acceptance issue is required.

- Install the release in Flow Launcher on Windows 10/11; check both themes (including dropdowns, scrollbars, context menus and viewer), copy a long transcript with ClipboardPlus or another clipboard manager running, verify both formats and full pasted text, close the launcher while the viewer is open, edit/copy and reopen to verify original text, export, refresh/delete and restart
- Test all 16 no-key services with authorized content; record availability and failures individually. Test both personal-key providers with configured keys, missing captions, and quota failures. Verify a chain with mixed keyed/keyless services, missing keys, cancellation and cache reuse versus refresh.
- Test an existing local URL service and speech endpoint with trusted audio tools; verify cancellation and cleanup. Persistent deletion failures are reported in the Flow Launcher log without printing paths or credentials.
- TubeTranscript.com: compare one native request against the browser result. The request and response contract is captured; independent live access is not yet verified

Automated tests use synthetic fixtures without external requests. They exercise all 15 additional hosted adapters, malformed JSON/HTML, sequence cancellation and actual timeout fallback, enabled provider filtering through the host, profile edits, separate deadlines, and release provenance. Coverage also includes tenth-attempt success without overlap, explicit personal-key chains through production adapters, missing-key failure and credential isolation, cache at the matching turn versus explicit refresh, HTTP/JSON quota hints, cooldown suppression, failure-to-settings navigation, and diagnostics for blocked export/audio cleanup. Passing CI does not establish real third-party availability.
