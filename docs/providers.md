# Provider scope

Reviewed 2026-12-09. Only the four requested services are in scope. Free web use does not imply free or authorized programmatic access.

| Provider | Integration | Status |
| --- | --- | --- |
| [YouTube Transcript AI](https://youtube-transcript.ai/youtube-transcript-api) | Official REST, 10 free requests/day | Implemented; live validation pending |
| [YTTranscript.ai](https://yttranscript.ai/api-docs) | Official REST, paid API plan | Implemented from documented contract; live validation pending |
| [TubeTranscript.com](https://tubetranscript.com/) | Web interface | Experimental adapter; request and response captured, native HTTP validation pending |
| Local / self-hosted | Existing HTTP API | Two modes implemented; live validation pending |

TranscriptAPI, Supadata and Groq are out of scope. Do not silently route requests to other services. TubeTranscript.com is explicitly selectable as experimental; no hidden fallback, automatic retry or access-control bypass. Do not evade paywalls, quotas, CAPTCHA, access controls, or impersonate browser fingerprints. An optional web adapter may perform ordinary authorized requests once its request/response contract and permitted automation are verified; it must not rely on arbitrary scripts or guessed endpoints. Do not confuse tubetranscript.com with tubetranscript.io.

## TubeTranscript.com (experimental)
Observed browser request: POST https://yt-to-text.com/api/v1/Subtitles with JSON {"video_id":"dQw4w9WgXcQ"}, application routing headers x-app-version: 1 and x-source: tubetranscript. Response HTTP 200 JSON with status READY and data.transcripts, each segment containing text t and start/end seconds s/e as decimal strings. The observed response contains 243 ordered segments, overlapping timings, blank videoID/title, and zero duration/progress metadata. Empty videoID is accepted only because the exact observed contract leaves it blank; a supplied mismatched ID fails. Full text is joined in source order without dropping repeated phrases. Blank title falls back to video ID in history. Numeric timing fields are also accepted, and malformed/non-ready/empty responses are rejected. Synthetic test fixtures use original invented text, not the captured transcript.
No browser credentials, Origin/Referer, fingerprint, tracking data, or raw capture are shipped. No retries on denied access, quotas or challenges. Independent native HTTP request could not be verified because the environment cannot resolve the host. The owner reports ordinary personal use is permitted, but no official third-party API agreement was independently verified; users should check service terms. The adapter is experimental and may stop working. See issue #2 for live acceptance.

## YouTube Transcript AI
GET https://youtube-transcript.ai/transcript/{videoId}.txt with a personal Bearer key. Full UTF-8 timestamped Markdown. Captions are required by the documented API. Repeated requests count toward quota, even if cached remotely.

## YTTranscript.ai
POST https://yttranscript.ai/api/v1/transcripts with a personal Bearer key and JSON {"ids":["dQw4w9WgXcQ"]}. Response: success, data array, matching videoId, title, lang, transcript array of text/offset/duration. No key is shipped with the plugin. Free web access does not include API access. Vendor advises server-side key handling; keep personal keys local and do not embed them in distributed code or browser scripts.

## Local / self-hosted
No model, server, GPU runtime, or AI dependency is installed or launched by the plugin.

### URL-to-text (recommended for a self-hosted gateway)
Configure the exact endpoint, e.g. http://127.0.0.1:8000/transcribe, optional Bearer token and optional model ID. This is our client contract for a user-operated service, not a standardized Whisper endpoint.

Request: POST JSON {"url":"https://www.youtube.com/watch?v=dQw4w9WgXcQ","videoId":"dQw4w9WgXcQ","model":"optional-model"}
Response: HTTP 200 JSON {"videoId":"dQw4w9WgXcQ","text":"Full transcript","language":"en","title":"Optional title"}
The server handles audio retrieval and recognition. The plugin does not ship a gateway server. Only a completed response is supported by this initial contract.

### OpenAI-compatible audio
Configure an existing endpoint ending in /audio/transcriptions, model ID, optional key and trusted user-installed yt-dlp and FFmpeg executable paths. The plugin fetches and segments audio, submits multipart requests, and joins the returned text. No automatic installation. Use URL-to-text if no local audio tooling is desired.

Loopback HTTP or HTTPS only, no redirects, no secrets in logs. No hidden fallback.

## Acceptance
Mock HTTP tests: exact request, ID matching, Unicode, quota, cancellation, limits, malformed payloads and endpoint validation. Live smoke tests use personal keys and authorized content; CI must not spend credits. Web adapters require permission where applicable, a verified contract and regression fixtures before enabling.
