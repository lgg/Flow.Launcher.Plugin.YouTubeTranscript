<div align="center">
  <img src="docs/assets/logo.svg" width="96" alt="YouTube Transcript logo">
  <h1>YouTube Transcript</h1>
  <p>Get YouTube transcripts without leaving Flow Launcher</p>
  <p><a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip"><strong>Download latest release</strong></a></p>
  <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.YouTubeTranscript"></a>
  <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/actions/workflows/build.yml"><img alt="Build and tests" src="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/actions/workflows/build.yml/badge.svg"></a>
  <img alt="Flow Launcher 2.1.4+" src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-2563eb">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4">
</div>

## Installation

Requires [Flow Launcher](https://www.flowlauncher.com/) 2.1.4 or newer on Windows 10/11.

Paste into Flow Launcher:

```text
pm install https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip
```

For manual updates, download the ZIP from [Releases](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases) and use `pm update <local ZIP path>`.

## Usage

1. Open **Settings → Plugins → YouTube Transcript** to choose a provider on the General tab and save its settings. New installations default to FreeTranscriptAPI (no key). Enable the provider chain in General for sequential fallback; existing explicit provider selections are preserved
2. Type `yt` followed by a YouTube URL or video ID and select **Get transcript**
3. Copy or open the transcript with or without timestamps when available

Use `yt` alone to paste a link from the clipboard or browse saved transcripts. Search history by title or video ID. Running jobs show the active provider, attempt number and elapsed time. The saved result shows its actual provider and language (or `auto` if unknown). After a chain failure, retry or choose **Edit provider chain** to open Flow Launcher settings. Jobs continue when the launcher is hidden; exiting Flow Launcher cancels running work.

## Features

- Background transcription and cancellation
- Local cache, searchable history, refresh and deletion
- Native background Unicode copying and separate plain/timestamped TXT exports
- Independent modeless built-in viewer with temporary edits; optional system or custom text editor
- Theme-aware settings and viewer, including dropdowns and menus
- Multiple providers, including self-hosted speech recognition

The built-in viewer is the default. Change it in **General → Open transcript** to the system TXT association or an installed editor executable. If an external editor fails, the built-in viewer opens the same text. Temporary edits never modify cached text. Older captions without stored timings need retranscription to obtain them.

## Providers

| Provider | Requirements |
| --- | --- |
| FreeTranscriptAPI | Default; no API key; timestamps when available |
| CleanTranscript, TubeTranscript.com, YouTubeTranscript.co, TranscriptNote, YouTuTranscript, TranscribeYouTube, YouTubeToTranscription, ScribeCue, YTTools.pro | No API key; recommended fallback order after FreeTranscriptAPI |
| TranscriptYouTube, TubeScribeAI, Chatzam, CopyYouTubeTranscript, DataToll, YouTube2Text | Additional no-key options; DataToll and YouTube2Text failed mobile probes |
| [YouTube Transcript AI](https://youtube-transcript.ai/youtube-transcript-api) | Free API key; timestamps |
| [YTTranscript.ai](https://yttranscript.ai/api-docs) | API-enabled paid plan; timestamps when returned |
| Local URL API | Existing URL-to-text server; optional timestamps |
| Local audio API | Existing OpenAI-compatible speech server, yt-dlp and FFmpeg; plain text |

Hosted providers require no local models or audio tools. The plugin never installs or starts an AI model. Caption services require available captions; self-hosted speech recognition can process audio. TubeTranscript uses an unofficial endpoint whose availability is not guaranteed. One attempt is the default. Optional fallback supports up to 20 named profiles with 1–10 distinct hosted providers, individually enabled entries, and a per-attempt timeout of 10, 15, 30, 45, 60 or 90 seconds. There is no shared chain deadline. Only the ten recommended no-key services are included by default. You can explicitly add either personal-key service (charges may apply); unavailable keys are reported as failed attempts without a network request. Local services remain single-provider only. The chain stops on the first valid result or cancellation; rate-limited services are temporarily skipped without delaying other providers. Hosted endpoints can change or impose limits.

For a saved video, **Use configured chain** considers its existing transcript only when the matching provider is reached. **Retranscribe video** always bypasses the saved transcript and requests a fresh result. A failed refresh leaves the previous result intact.

See [provider setup and API contracts](docs/providers.md).

## Privacy

Each attempted hosted service receives the selected video ID or URL. A personal API key goes only to its own provider and is encrypted at rest using Windows DPAPI. YouTube2Text is an experimental public archive service; avoid sending sensitive or unlisted video IDs to services you do not trust. Audio is sent only to the configured speech endpoint. Temporary audio is deleted with bounded retries; persistent cleanup failures are reported in the Flow Launcher log. Transcripts stay on disk until deleted.

## Build from source

On Windows with the .NET 9 SDK (9.0.200 or newer feature band):

```powershell
python -m unittest discover -s scripts -p "test_*.py"
dotnet build YouTubeTranscript.slnx -c Release
dotnet run --project tests/Core.Tests/Core.Tests.csproj -c Release --no-build --no-restore
dotnet run --project tests/Host.Tests/Host.Tests.csproj -c Release --no-build --no-restore
dotnet publish src/Plugin/Flow.Launcher.Plugin.YouTubeTranscript.csproj -c Release --no-build --no-restore -o package
```

CI builds and tests the PR merge tree once, then publishes the same verified ZIP from master without compiling or running tests again. See [release validation](docs/validation.md).
