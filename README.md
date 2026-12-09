<div align="center">
  <img src="docs/assets/logo.svg" width="100" alt="YouTube Transcript logo">
  <h1>YouTube Transcript for Flow Launcher</h1>
  <p><strong>From video link to full text, without leaving your launcher</strong></p>
  <p><a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases"><img alt="Releases" src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.YouTubeTranscript?label=release"></a> <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4"> <img alt="Development" src="https://img.shields.io/badge/status-in%20development-orange"></p>
  <p><a href="#workflow">Workflow</a> · <a href="#providers">Providers</a> · <a href="#installation">Installation</a> · <a href="#development">Development</a></p>
</div>

> **Pre-release:** the plugin is under development. No tested installable release is available yet.

## Workflow

The intended experience is simple: open [Flow Launcher](https://www.flowlauncher.com/), type `yt`, paste a YouTube video URL, and select the transcription action. Close the launcher and continue working; return to the same URL or the history menu to copy the entire result.

## Planned features

- Native light and dark themes
- Background jobs independent of the current search query
- Local transcript history and cache keyed by video and language
- Explicit retry, refresh, cancellation and deletion
- Full Unicode clipboard text, without result-row truncation
- Optional local text-file access
- Multiple independently configurable providers

## Providers

The backend is intentionally provider-independent. The proposed first providers are documented in [provider evaluation](docs/providers.md). Hosted URL APIs need only a user-provided API key; an existing OpenAI-compatible speech server can be connected by URL. The plugin will not install or manage AI models.

Provider limits may change. Existing captions and speech recognition are distinct capabilities.

## Installation

Target: Windows 10/11 and Flow Launcher 2.1.4 or newer. After a verified release is published, download its plugin ZIP from [Releases](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases) and use `pm install <local ZIP path>` in Flow Launcher. No release is currently claimed to be available.

## Development

Target stack: C#, .NET 9, WPF and Flow Launcher SDK 5.3.2. See [development policy](AGENTS.md). CI is not to run until implementation and code audits are complete.

## Privacy

Requests to hosted services can disclose the selected video URL or audio to those services. Credentials must remain local, and the plugin must not silently switch to a paid provider or upload audio to a different provider. Use the tool only for content you are authorized to process.
