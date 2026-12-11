<div align="center">
  <img src="docs/assets/logo.svg" width="100" alt="YouTube Transcript logo">
  <h1>YouTube Transcript</h1>
  <p><strong>Copy, read and save YouTube transcripts directly in Flow Launcher.</strong></p>
  <p>Retrieve existing captions without opening another website or installing an AI model.<br>Choose from 16 no-key services, two personal-key APIs or your own transcription server.</p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip"><img src="https://img.shields.io/badge/DOWNLOAD-e52c3b?style=for-the-badge&logo=github&logoColor=white" alt="Download latest release"></a>
  </p>
  <p>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest"><img src="https://img.shields.io/github/v/release/lgg/Flow.Launcher.Plugin.YouTubeTranscript?color=e52c3b" alt="Latest release"></a>
    <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/lgg/Flow.Launcher.Plugin.YouTubeTranscript/build.yml?event=pull_request&amp;label=CI&amp;logo=github&amp;logoColor=white" alt="CI status"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-e52c3b" alt="MIT License"></a>
    <img src="https://img.shields.io/badge/Flow%20Launcher-2.1.4%2B-e52c3b" alt="Flow Launcher 2.1.4 or later">
    <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078d4" alt="Windows 10 and 11">
  </p>
  <p>
    <a href="#features">Features</a> ·
    <a href="#installation">Installation</a> ·
    <a href="#getting-started">Getting started</a> ·
    <a href="#providers">Providers</a> ·
    <a href="#privacy">Privacy</a> ·
    <a href="#feedback">Feedback</a> ·
    <a href="#documentation">Documentation</a>
  </p>
</div>

---

<div align="center">
  <p><a id="quick-installation"></a><strong>Quick installation</strong></p>
  <p>Open Flow Launcher, paste the command below and select the install result.</p>
</div>

```text
pm install https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip
```

<p align="center">For easier installation and updates, we recommend <a href="https://github.com/lgg/Flow.Launcher.Plugin.GitHubPluginManager">GitHub Plugin Manager</a>. With the manager installed, run:</p>

```text
ghpm install lgg/Flow.Launcher.Plugin.YouTubeTranscript
```

---

<h2 align="center">Features</h2>

<table width="100%">
  <thead>
    <tr>
      <th width="300">Feature</th>
      <th width="740">What you can do</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><strong>One request or automatic fallback</strong></td>
      <td>Choose a single provider, or try your own ordered chain until one succeeds.</td>
    </tr>
    <tr>
      <td><strong>Background jobs</strong></td>
      <td>Keep using your computer while a request runs. See the active provider, elapsed time and attempt number; cancel when needed.</td>
    </tr>
    <tr>
      <td><strong>Full-text copying and export</strong></td>
      <td>Copy Unicode text in full or export plain and timestamped TXT files when timings are available.</td>
    </tr>
    <tr>
      <td><strong>Searchable local history</strong></td>
      <td>Find previous transcripts by title or video ID, reuse a saved result, refresh it or delete it.</td>
    </tr>
    <tr>
      <td><strong>Independent text viewer</strong></td>
      <td>Read and temporarily edit text without changing the saved transcript. Use the built-in viewer, system TXT app or your preferred editor.</td>
    </tr>
    <tr>
      <td><strong>Native Windows experience</strong></td>
      <td>Theme-aware settings and viewer, support for light and dark themes.</td>
    </tr>
  </tbody>
</table>

---

<h2 align="center">Installation</h2>

**Requirements:** Windows 10/11 and Flow Launcher **2.1.4 or newer**.

1. Download the [latest plugin ZIP](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases/latest/download/Flow.Launcher.Plugin.YouTubeTranscript.zip).
2. Keep the ZIP intact and open Flow Launcher.
3. Enter `pm install` followed by the ZIP's local path, then select the install result. Restart Flow Launcher if prompted.

Alternatively, use one of the commands in [Quick installation](#quick-installation).

Already installed? Use GitHub Plugin Manager or download the latest ZIP and run `pm update <local ZIP path>` in Flow Launcher.

---

<a id="quick-start"></a>
<h2 align="center">Getting started</h2>

1. Open Flow Launcher and type `yt` followed by a YouTube URL or video ID.
2. Select **Get transcript**. The default provider is FreeTranscriptAPI; no key is required.
3. When the result is ready, copy the complete transcript, open it in the viewer or choose the timestamped version when available.

Type `yt` alone to browse history or paste a video link from the clipboard. To change the service or enable fallback, open **Settings → Plugins → YouTube Transcript → General** and save your selection.

---

<h2 align="center">Providers</h2>

<table width="100%">
  <thead>
    <tr>
      <th width="300">Mode</th>
      <th width="740">What you need</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><strong>No API key</strong></td>
      <td>16 caption services; no local tools or account required by the plugin.</td>
    </tr>
    <tr>
      <td><strong>Personal API key</strong></td>
      <td>YouTube Transcript AI or YTTranscript.ai; the latter requires an API-enabled paid plan.</td>
    </tr>
    <tr>
      <td><strong>Self-hosted</strong></td>
      <td>Your own URL-to-text API, or an OpenAI-compatible speech endpoint with trusted yt-dlp and FFmpeg executables.</td>
    </tr>
  </tbody>
</table>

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

---

<h2 align="center">Privacy</h2>

The selected video ID or URL is sent only to services actually attempted. Personal keys are encrypted with Windows DPAPI and sent only to their corresponding service. Transcripts are stored locally until you delete them. Audio is sent only to your configured speech endpoint. Avoid sharing sensitive or unlisted video IDs with untrusted services, particularly experimental archive services.

---

<h2 align="center">Feedback</h2>

Found a bug or a provider that no longer works? [Open an issue](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/issues/new) with your Flow Launcher version, plugin version, selected provider and a reproducible example. Never include API keys or private transcript text.

---

<h2 align="center">Documentation</h2>

- [Provider setup and contracts](docs/providers.md)
- [Build and validation instructions](docs/validation.md)
- [Release history](https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases)

---

<h2 align="center">License</h2>

Licensed under the [MIT License](LICENSE).

---

<div align="center">
  <a href="https://github.com/lgg/youtube-transcript-mobile">YouTube Transcript Mobile</a> · <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/releases">Releases</a> · <a href="https://github.com/lgg/Flow.Launcher.Plugin.YouTubeTranscript/issues">Issues</a>
</div>
