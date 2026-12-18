# Vortex Downloader

<p align="left">
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=for-the-badge&logo=windows" alt="Windows" />
  <img src="https://img.shields.io/badge/Framework-.NET%20WPF%204.8-512BD4?style=for-the-badge&logo=dotnet" alt=".NET Framework 4.8 WPF" />
  <img src="https://img.shields.io/badge/Engines-yt--dlp%20%E2%80%A2%20FFmpeg%20%E2%80%A2%20Deno-6366F1?style=for-the-badge" alt="Engines" />
  <img src="https://img.shields.io/badge/Created%20by-Grey-EC4899?style=for-the-badge" alt="Created by Grey" />
</p>

**Vortex Downloader** is a native dark-mode all-in-one Windows desktop downloader for **YouTube**, **TikTok**, and **Instagram**, created by **Grey**. Built with C# WPF and powered by `yt-dlp`, `FFmpeg`, and `Deno`.

---

## Features

- **All-in-One Platform Support**
  - **YouTube**: Videos, Shorts, Playlists, and Music links
  - **TikTok**: Watermark-free video and clip downloads (`tiktok.com`, `vm.tiktok.com`, `vt.tiktok.com`)
  - **Instagram**: Reels, Posts, Carousels, and Stories
- **11 Quality & Format Presets**
  - **Video (MP4)**: Best Quality, Compatible MP4 (`H.264 + AAC`), 4K (`2160p`), 2K (`1440p`), Full HD (`1080p`), HD (`720p`), SD (`480p`)
  - **Audio Only**: MP3 (`320k` / best VBR), M4A (`AAC`), FLAC (`Lossless`), WAV
- **Batch Queue & Clipboard Auto-Catch**
  - Paste multiple URLs at once (one per line) with automatic URL extraction and deduplication
  - Toggle **Auto-Catch Clipboard** to automatically add copied YouTube, TikTok, or Instagram links
  - Run `1` to `4` concurrent downloads with live progress bar, speed, ETA, file size, and per-item engine logs
- **Media Preview & Metadata**
  - Click **Preview Info** to inspect thumbnail, platform badge, creator/uploader, duration, and max resolution before downloading
  - Optional thumbnail embedding, metadata tagging, English subtitle embedding, and full playlist downloading
- **Smart Storage & History**
  - Automatically organizes downloads into `YouTube`, `TikTok`, `Instagram`, and `Other` subfolders (configurable)
  - Persistent download history (up to 200 items) with **Open File**, **Folder**, and **Re-Queue** actions
- **Cookie Support for Restricted Content**
  - Read cookies directly from **Microsoft Edge**, **Google Chrome**, **Brave**, **Mozilla Firefox**, or a custom Netscape `cookies.txt` file
- **Built-in Engine Manager**
  - One-click download and update for official `yt-dlp.exe`, `ffmpeg.exe`, `ffprobe.exe`, and `deno.exe` binaries
  - One-click **Create Desktop Shortcut** button in **Settings & Engines**

---

## Format Presets

| Preset | Description | Output |
|---|---|---|
| **Best Quality Video (MP4)** | Highest available video + audio merged to MP4 | `.mp4` |
| **Compatible MP4 (H.264 + AAC)** | Maximum compatibility with Windows Media Player, phones & editors | `.mp4` |
| **4K Ultra HD (2160p MP4)** | Best stream capped at 2160p | `.mp4` |
| **2K QHD (1440p MP4)** | Best stream capped at 1440p | `.mp4` |
| **Full HD (1080p MP4)** | Best stream capped at 1080p | `.mp4` |
| **HD (720p MP4)** | Best stream capped at 720p | `.mp4` |
| **SD (480p MP4)** | Best stream capped at 480p | `.mp4` |
| **Audio Only - MP3** | Extracted best quality MP3 | `.mp3` |
| **Audio Only - M4A** | Extracted AAC audio | `.m4a` |
| **Audio Only - FLAC** | Lossless audio extraction | `.flac` |
| **Audio Only - WAV** | Uncompressed WAV audio | `.wav` |

---

## Quick Start

### Option 1: Run Pre-Built Package
1. Download and extract the release archive.
2. Launch **`Vortex Downloader.exe`**.
3. If `tools\` is not pre-populated, click **Install Engines** in the top bar for automatic one-time setup of `yt-dlp`, `FFmpeg`, and `Deno`.
4. Paste any YouTube, TikTok, or Instagram link, choose your preset, and click **Download Now**.

### Option 2: Build from Source (Windows)

#### Prerequisites
- Windows 10 or Windows 11 (x64)
- .NET Framework 4.8 (included with Windows; uses `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\msbuild.exe` — no Visual Studio required)

#### Build & Setup
```powershell
# 1. Build Vortex Downloader.exe
powershell -ExecutionPolicy Bypass -File .\Build.ps1

# 2. (Optional) Download yt-dlp, FFmpeg, and Deno into .\tools\
powershell -ExecutionPolicy Bypass -File .\Install-Engines.ps1

# 3. Launch the app
& ".\Vortex Downloader.exe"
```

#### Run Unit Tests & UI Smoke Test
```powershell
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /platform:x64 /out:obj\VortexDownloaderTests.exe `
  /r:"$fw\System.Net.Http.dll" /r:"$fw\System.IO.Compression.dll" `
  /r:"$fw\System.IO.Compression.FileSystem.dll" /r:"$fw\System.Web.Extensions.dll" `
  Tests\VortexDownloaderTests.cs Models\*.cs Services\EngineLocator.cs Services\YtDlpService.cs

.\obj\VortexDownloaderTests.exe
& ".\Vortex Downloader.exe" --smoke-test
```

---

## Project Structure

```text
VortexDownloader/
├── App.xaml / App.xaml.cs         # WPF dark theme styles, converters, startup & smoke-test hook
├── MainWindow.xaml / .cs          # Main UI (Downloader, History, Settings & Engines tabs)
├── Converters.cs                  # XAML value converters
├── Models/
│   ├── AppSettings.cs             # Persistent settings & HistoryEntry models
│   ├── DownloadItem.cs            # Observable queue item model
│   ├── FormatPreset.cs            # Video/audio presets & yt-dlp format flags
│   ├── MediaInfo.cs               # Parsed preview metadata model
│   └── PlatformKind.cs            # YouTube / TikTok / Instagram URL detection & extraction
├── Services/
│   ├── EngineInstaller.cs         # Downloads yt-dlp, FFmpeg & Deno from official releases
│   ├── EngineLocator.cs           # Locates binaries and queries versions
│   ├── SettingsService.cs         # JSON persistence in %LOCALAPPDATA%\VortexDownloader
│   ├── ShortcutHelper.cs          # Explorer reveal & Desktop .lnk creation
│   └── YtDlpService.cs            # yt-dlp metadata fetcher, runner & live progress parser
├── Properties/
│   └── AssemblyInfo.cs            # Assembly metadata & Grey credit
├── Tests/
│   └── VortexDownloaderTests.cs   # Unit test suite
├── tools/                         # Runtime binaries (yt-dlp.exe, ffmpeg.exe, ffprobe.exe, deno.exe)
├── Build.ps1                      # Standalone MSBuild release script
├── Install-Engines.ps1            # CLI helper to install/update tools\
├── VortexDownloader.csproj        # MSBuild project file
└── app.ico                        # Multi-size application icon
```

---

## Paths & Storage

| Item | Default Location |
|---|---|
| **Downloads Folder** | `%USERPROFILE%\Downloads\VortexDownloader\` |
| **Settings & History** | `%LOCALAPPDATA%\VortexDownloader\` (`settings.json`, `history.json`) |
| **Engine Binaries** | `.\tools\` (falls back to `%LOCALAPPDATA%\VortexDownloader\tools\`) |

---

## Troubleshooting

- **YouTube HD/4K formats missing or JS challenge error**  
  Ensure `deno.exe` is installed by clicking **Install Engines** / **Update All Engines** inside the app. `yt-dlp` requires Deno (`--js-runtimes deno`) alongside `ejs:github` for modern YouTube challenges.
- **Instagram login required / rate-limited or age-restricted YouTube videos**  
  Open **Settings & Engines** → **Browser Cookies Source** and choose your browser or a `cookies.txt` file. On Windows, **Firefox** or an exported `cookies.txt` works most reliably if Chromium browsers (Chrome/Edge/Brave) lock their cookie database while running.

---

## Credits

- **Created by Grey**
- Powered by:
  - [yt-dlp](https://github.com/yt-dlp/yt-dlp)
  - [FFmpeg](https://ffmpeg.org/) via [yt-dlp/FFmpeg-Builds](https://github.com/yt-dlp/FFmpeg-Builds)
  - [Deno](https://deno.com/)

---

## Disclaimer

This tool is intended for personal and educational use (downloading your own content or media you have permission to save). Please respect platform terms of service and applicable copyright laws.
