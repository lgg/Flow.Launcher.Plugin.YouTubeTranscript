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

Use `yt` alone to paste a link from the clipboard or browse saved transcripts. Search history by title or video ID. Jobs continue when the launcher is hidden; exiting Flow Launcher cancels running work.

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

Hosted providers require no local models or audio tools. The plugin never installs or starts an AI model. Caption services require available captions; self-hosted speech recognition can process audio. TubeTranscript uses an unofficial endpoint whose availability is not guaranteed. One attempt is the default. Optional fallback supports up to 20 named profiles, individually enabled providers, separate single-request and per-profile deadlines, and uses the configured order (1–10 distinct no-key providers), stops at the first successful result, and offers per-attempt timeouts of 10, 15, 30, 45, 60 or 90 seconds. No paid or local service is called by the fallback chain. Hosted endpoints can change or impose limits.

See [provider setup and API contracts](docs/providers.md).

## Privacy

Hosted services receive the selected video ID or URL. Audio is sent only to the configured speech endpoint. API keys are encrypted with Windows DPAPI. Transcripts stay on disk until deleted.

## Build from source

On Windows with the .NET 9 SDK:

```powershell
dotnet build YouTubeTranscript.slnx -c Release
dotnet run --project tests/Core.Tests/Core.Tests.csproj -c Release --no-build --no-restore
dotnet run --project tests/Host.Tests/Host.Tests.csproj -c Release --no-build --no-restore
dotnet publish src/Plugin/Flow.Launcher.Plugin.YouTubeTranscript.csproj -c Release --no-build --no-restore -o package
```
