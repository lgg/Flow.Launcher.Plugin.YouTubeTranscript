<div align="center">
  <img src="docs/assets/logo.svg" width="100" alt="YouTube Transcript">
  <h1>YouTube Transcript for Flow Launcher</h1>
  <p><strong>From video link to full text, without leaving your launcher</strong></p>
  <p><a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases"><img alt="Release" src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.YouTubeTranscript?label=release"></a> <img alt="Flow Launcher 2.1.4+" src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-2563eb"> <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078d4"></p>
  <p><a href="#workflow">Workflow</a> · <a href="#providers">Providers</a> · <a href="#installation">Installation</a> · <a href="#development">Development</a></p>
</div>

> **Pre-release:** check [Releases](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases) for verified builds. Provider availability and physical Windows acceptance are documented below.

## Workflow

1. Open [Flow Launcher](https://www.flowlauncher.com/) and type `yt`.
2. Paste a YouTube link, select **Get transcript**, and continue working.
3. Return to the link or history and select **Copy full transcript**.

The plugin is designed for native light and dark themes, background processing, local history, explicit cancellation and refresh, and full Unicode clipboard text. A failed refresh must not replace the previous successful result.

## Providers

| Provider | Setup | Capability |
| --- | --- | --- |
| YouTube Transcript AI | Free personal API key | Captions as Markdown |
| YTTranscript.ai | Personal paid API key | Plain text captions |
| Local endpoint | Existing URL-to-text service or OpenAI-compatible audio API | Speech recognition without a mandatory cloud service |
| TubeTranscript.com (experimental) | No API key | Captions from observed public web endpoint |

TubeTranscript.com is experimental: its request and response were captured in a working browser session, but direct native HTTP access is not yet independently verified. The plugin does not use browser cookies, spoof browser headers, or bypass service controls. Hosted URL providers and the self-hosted URL-to-text mode do not require local tools. OpenAI-compatible audio mode requires separately installed yt-dlp and FFmpeg. The plugin does not install any model or run its own speech server. Provider quotas and terms may change; see [provider evaluation](docs/providers.md).

Configure the selected provider in **Flow Launcher Settings → Plugins → YouTube Transcript**. Keys are protected for the current Windows user using DPAPI. No automatic provider fallback is enabled.

## Installation

Target: Windows 10/11 and Flow Launcher 2.1.4+. Once a verified release exists, download the plugin ZIP from [Releases](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases) and use `pm install <local ZIP path>`.

## Development

Requires .NET 9 SDK and Windows for the WPF host.

```powershell
dotnet run --project tests/Core.Tests/Core.Tests.csproj -c Release
dotnet run --project tests/Host.Tests/Host.Tests.csproj -c Release
dotnet publish src/Plugin/Flow.Launcher.Plugin.YouTubeTranscript.csproj -c Release -o package
```

See [validation gates](docs/validation.md) and [development policy](AGENTS.md). CI is to run only after implementation and audits.

## Privacy

Hosted URL providers receive the selected video ID or URL. Speech providers receive audio chunks only when explicitly selected. Credentials stay in the local plugin settings. Successful transcripts stay on disk until deleted. Use the plugin for content you are authorized to process.
