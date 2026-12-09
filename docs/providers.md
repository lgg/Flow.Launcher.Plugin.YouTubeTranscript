# Provider evaluation

Reviewed 2026-12-09; quotas are vendor statements, not guaranteed runtime availability.

| Provider | API allowance | Capability | Integration |
| --- | --- | --- | --- |
| [YouTube Transcript AI](https://youtube-transcript.ai/youtube-transcript-api) | 10 requests/day | Existing captions | Bearer key, GET /transcript/{id}.txt |
| [TranscriptAPI](https://transcriptapi.com/docs/api/) | 100 one-time credits | Existing captions | Bearer key, JSON text field |
| [Supadata](https://docs.supadata.ai/get-transcript) | 100 credits/month | Captions; generated speech where plan permits | x-api-key, JSON, 202 job polling |
| [Groq](https://console.groq.com/docs/speech-to-text) | Free account rate limits, 25 MB per audio upload | Speech recognition | OpenAI-compatible multipart |
| [Speaches](https://speaches.ai/usage/speech-to-text/) or existing compatible server | User-hosted | Speech recognition | Configurable /v1/audio/transcriptions endpoint |
| [YouTube Transcript IO](https://www.youtube-transcript.io/api) | Free web allowance; API paid | Captions | Basic token; not first choice |
| Tactiq, TubeTranscript, YTTranscript.AI | Free web tools | Varies | No documented public API verified; not supported by scraping |

Supadata native costs one credit, generated speech costs two per minute; confirm actual plan eligibility before enabling generation. Polling is free. Do not automatically start generation or cross-provider uploads. TranscriptAI returns timestamped Markdown; keep original text or offer an explicit clean-copy transformation. Provider selection and fallback are user-controlled. No API credentials committed, no proxy of our own required.

Local mode connects to an already-running endpoint; never installs or downloads a model. An audio-based endpoint needs audio bytes, not a YouTube URL. Use a user-configured trusted audio extractor for authorized public videos or a separately hosted URL-to-text service. No shell command interpolation or implicit installation. Prefer loopback HTTP; non-loopback HTTPS only. Local URL, model ID, optional token and connection test are settings. No hidden fallback to cloud.

## Acceptance
Mock HTTP response tests must cover Unicode, response limits, quota errors, absent captions, asynchronous jobs, cancellation, redirects, malformed payloads and endpoint validation. Live smoke tests require user-provided keys; CI must not spend credits.
