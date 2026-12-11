<div align="center">
  <img src="docs/assets/logo.svg" width="112" alt="YouTube Transcript logo">
  <h1>YouTube Transcript</h1>
  <p>Copy, read and save YouTube transcripts directly in Flow Launcher.</p>
  <p><a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip"><img alt="Download latest release" src="https://img.shields.io/badge/Download-latest_release-e52c3b?style=for-the-badge&logo=github&logoColor=white"></a></p>
  <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.YouTubeTranscript"></a>
  <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/actions/workflows/build.yml"><img alt="Build and tests" src="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/actions/workflows/build.yml/badge.svg?event=pull_request"></a>
  <img alt="Flow Launcher 2.1.4+" src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-2563eb">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4">
  <p><a href="#installation">Installation</a> · <a href="#quick-start">Quick start</a> · <a href="#providers">Providers</a> · <a href="#privacy">Privacy</a></p>
</div>

Get existing YouTube captions without opening another website, copying them manually or installing an AI model. Choose from **16 services that require no API key**, two personal-key APIs, or your own transcription server. Keep your results in a searchable local history and copy the full text with or without timestamps.

## Installation

Requires [Flow Launcher](https://www.flowlauncher.com/) 2.1.4 or newer on Windows 10/11.

Open Flow Launcher and paste:

```text
pm install https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip
```

Already installed? Download the latest ZIP from [Releases](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases) and use `pm update <local ZIP path>` in Flow Launcher.

## Quick start

1. Open Flow Launcher and type `yt` followed by a YouTube URL or video ID.
2. Select **Get transcript**. The default provider is FreeTranscriptAPI; no key is required.
3. When the result is ready, copy the complete transcript, open it in the viewer or choose the timestamped version when available.

Type `yt` alone to browse history or paste a video link from the clipboard. To change the service or enable fallback, open **Settings → Plugins → YouTube Transcript → General** and save your selection.

## Features

| | |
| --- | --- |
| **One request or automatic fallback** | Choose a single provider, or try your own ordered chain until one succeeds. |
| **Background jobs** | Keep using your computer while a request runs. See the active provider, elapsed time and attempt number; cancel when needed. |
| **Full-text copying and export** | Copy Unicode text in full or export plain and timestamped TXT files when timings are available. |
| **Searchable local history** | Find previous transcripts by title or video ID, reuse a saved result, refresh it or delete it. |
| **Independent text viewer** | Read and temporarily edit text without changing the saved transcript. Use the built-in viewer, system TXT app or your preferred editor. |
| **Native Windows experience** | Theme-aware settings and viewer, support for light and dark themes. |

## Providers

| Mode | What you need |
| --- | --- |
| **No API key** | 16 caption services; no local tools or account required by the plugin. |
| **Personal API key** | YouTube Transcript AI or YTTranscript.ai; the latter requires an API-enabled paid plan. |
| **Self-hosted** | Your own URL-to-text API, or an OpenAI-compatible speech endpoint with trusted yt-dlp and FFmpeg executables. |

### Sequential fallback

By default, the plugin makes one explicit request. Enable a provider chain to try services sequentially instead. Each profile can contain up to 10 distinct hosted providers, with individual enable/disable controls, configurable order and a timeout of 10–90 seconds per attempt. Save up to 20 named profiles.

<details>
<summary>Recommended chain and additional providers</summary>

The default recommended chain, in order:

1. FreeTranscriptAPI
2. CleanTranscript
3. TubeTranscript.com
4. YouTubeTranscript.co
5. TranscriptNote
6. YouTuTranscript
7. TranscribeYouTube
8. YouTubeToTranscription
9. ScribeCue
10. YTTools.pro

Additional no-key options: TranscriptYouTube, TubeScribeAI, Chatzam, CopyYouTubeTranscript, DataToll and YouTube2Text. The last two are experimental and failed previous mobile probes.

Personal-key providers are never added automatically. You may explicitly include them in a chain; charges may apply. Local services are single-provider only.

</details>

For a saved video, **Use configured chain** can reuse the saved transcript when its matching provider is reached. **Retranscribe video** requests a fresh result and preserves the previous result if the request fails.

> Hosted services retrieve available captions, not necessarily fresh speech recognition. They may change, impose quotas or be temporarily unavailable. Timestamp availability depends on the response. Automated checks cover provider contracts, but do not guarantee live service availability.

[Provider setup and details](docs/providers.md)

## Privacy

The selected video ID or URL is sent only to services actually attempted. Personal keys are encrypted with Windows DPAPI and sent only to their corresponding service. Transcripts are stored locally until you delete them. Audio is sent only to your configured speech endpoint. Avoid sharing sensitive or unlisted video IDs with untrusted services, particularly experimental archive services.

## Feedback

Found a bug or a provider that no longer works? [Open an issue](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/issues/new) with your Flow Launcher version, plugin version, selected provider and a reproducible example. Never include API keys or private transcript text.

<details>
<summary>For developers</summary>

See [provider contracts](docs/providers.md), [build and validation instructions](docs/validation.md), and the [release history](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases).

</details>

---

<div align="center">
  <a href="https://github.com/lgg/youtube-transcript-mobile">YouTube Transcript Mobile</a> · <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases">Releases</a> · <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/issues">Issues</a>
</div>
