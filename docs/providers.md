# Provider setup

Free web use does not imply free or authorized programmatic access.

| Provider | Integration | Status |
| --- | --- | --- |
| [YouTube Transcript AI](https://youtube-transcript.ai/youtube-transcript-api) | Official REST, 10 free requests/day | Implemented; live validation pending |
| [YTTranscript.ai](https://yttranscript.ai/api-docs) | Official REST, paid API plan | Implemented from documented contract; live validation pending |
| [TubeTranscript.com](https://tubetranscript.com/) | Web interface | Experimental adapter; request and response captured, native HTTP validation pending |
| Local / self-hosted | Existing HTTP API | Two modes implemented; live validation pending |

Single-provider mode sends an explicit request; optional chain mode tries the configured hosted services sequentially. TubeTranscript.com is experimental and may change or become unavailable.

## TubeTranscript.com (experimental)
No account, API key or local tools are required by the adapter. The segment start field supplies real timecodes; the end field is validated. The plain variant contains the same caption text without timecodes. It retrieves existing captions via an unofficial web endpoint, so availability may change. The request and response format were captured in a browser and covered by synthetic tests; independent live access from the installed plugin remains unverified. No browser credentials or access-control bypasses are used. See [manual acceptance](validation.md).

## YouTube Transcript AI
GET https://youtube-transcript.ai/transcript/{videoId}.txt with a personal Bearer key. Full UTF-8 timestamped Markdown; the plugin separates caption paragraphs from metadata and provides both text variants. Captions are required by the documented API. Repeated requests count toward quota, even if cached remotely.

## YTTranscript.ai
POST https://yttranscript.ai/api/v1/transcripts with a personal Bearer key and JSON {"ids":["dQw4w9WgXcQ"]}. Response: success, data array, matching videoId, title, lang, transcript array of text/offset/duration (seconds). Both variants are available when all nonempty segments contain valid offsets. No key is shipped with the plugin. Free web access does not include API access. Vendor advises server-side key handling; keep personal keys local and do not embed them in distributed code or browser scripts.

## Local / self-hosted
No model, server, GPU runtime, or AI dependency is installed or launched by the plugin.

### URL-to-text (recommended for a self-hosted gateway)
Configure the exact endpoint, e.g. http://127.0.0.1:8000/transcribe, optional Bearer token and optional model ID. This is our client contract for a user-operated service, not a standardized Whisper endpoint.

Request: POST JSON {"url":"https://www.youtube.com/watch?v=dQw4w9WgXcQ","videoId":"dQw4w9WgXcQ","model":"optional-model"}
Response: HTTP 200 JSON {"videoId":"dQw4w9WgXcQ","text":"Full transcript","language":"en","title":"Optional title"}
Optional `timestampedText` (string) supplies a second, timestamped representation; omit it if unavailable. `text` is the plain variant. The server handles audio retrieval and recognition. The plugin does not ship a gateway server. Return a completed response.

### OpenAI-compatible audio
Configure an existing endpoint ending in /audio/transcriptions, model ID, optional key and trusted user-installed yt-dlp and FFmpeg executable paths. The plugin fetches and segments audio, submits multipart requests, and joins the returned text. This JSON mode returns plain text only; no timestamps are fabricated. No automatic installation. Use URL-to-text if no local audio tooling is desired.

Loopback HTTP or HTTPS only, no redirects, no secrets in logs. No hidden fallback.

## Validation
See [release validation](validation.md) for automated checks and live provider acceptance.


## Hosted caption providers and fallback

The provider registry follows the mobile application's recommended order: FreeTranscriptAPI → CleanTranscript → TubeTranscript.com → YouTubeTranscript.co → TranscriptNote → YouTuTranscript → TranscribeYouTube → YouTubeToTranscription → ScribeCue → YTTools.pro. Additional optional services: TranscriptYouTube, TubeScribeAI, Chatzam, CopyYouTubeTranscript, DataToll and YouTube2Text (the last two failed mobile probes and are labeled experimental in the UI). See [mobile provider contracts](https://github.com/lgg/youtube-transcript-mobile/blob/master/docs/providers.md). No credentials are sent to these services. Existing users retain their selected provider. Single-attempt mode is the default; optional fallback uses up to 10 unique hosted providers, up to 20 named profiles, independently enabled entries and a configurable timeout per attempt (independent of the single-request timeout). The two personal-key providers may be explicitly included but are never added automatically. Missing or undecryptable keys fail that attempt without making a network request. Local services are not chain candidates. Each attempted service receives the selected video ID or URL; a personal key is never sent to another provider. YouTube2Text may be a public archive service; avoid sending sensitive video IDs to untrusted services. The chain stops on the first valid result or cancellation, with no global timeout truncating later attempts.

### Cooldown and cache semantics

A hosted 429 records a monotonic in-memory cooldown immediately from Retry-After or X-RateLimit-Reset (conservative one-minute default). A bounded JSON error body (up to 8 KiB) can extend the cooldown via retryAfter; a documented TranscribeYouTube RATE_LIMITED response also honors its JSON hint and headers. HTTP 503 with Retry-After pauses that service. Delays are bounded to one second–seven days. Other chain entries proceed immediately. The plugin does not schedule retries or revisit a failed source. Hosted requests use exact HTTP/1.1 and close the connection to avoid stale pooled-connection reuse; the underlying .NET transport may recover a connection before a request is delivered. Cookies and redirects are disabled.

For an already saved video, Use configured chain checks the existing canonical cached transcript only when its matching source is reached. Retranscribe video always bypasses cache. Successful cached reuse does not rewrite the record; a new successful result atomically replaces it. Failed attempts never create history records or overwrite the previous successful transcript.

Provider availability is not guaranteed by fixtures. CopyYouTubeTranscript retrieves archived SRT, not fresh speech recognition. Chatzam and YouTube2Text use their observed/documented lang=en request. DataToll and YouTube2Text are not in the default order. No browser credentials, anti-bot tokens or access-control bypasses are used.
