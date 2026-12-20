# Draggy

Change a file's format with one gesture, on Windows and macOS.

This page describes the Windows app. See [macOS](#macos) for the Mac version.

**Hold Shift and drag a file in File Explorer (or on the Desktop).** A circular wheel of formats opens under
your cursor. Drop the file on a format, and the converted copy appears next to the original. The original file is
never changed.

<img src="docs/wheel.png" width="360" alt="Draggy format wheel">

The wheel follows your Windows light or dark theme, and the highlighted format uses your Windows accent colour.

- Drop in the middle of the wheel to cancel.
- You can drag several files at once (for example, press Ctrl+A, then Shift+drag). The wheel only shows formats that
  every selected file can be converted to.
- When you drop more than one file, Draggy asks where to save the results:
  - **New folder**: created next to the files. You can type its name; it starts as "Converted to PNG".
  - **Next to the originals**
  - **Choose a folder…**: the standard Windows folder picker, which also has a *New folder* button.

  Press Enter to convert or Esc to cancel. Draggy remembers your last choice.

  <img src="docs/save-dialog.png" width="400" alt="Where to save dialog">
- A notification appears when the conversion finishes. Click it to open the new file's folder.

## Remove background (AI)

For any image, drop it on **Remove BG** at the top of the wheel. Draggy saves `photo (no bg).png` with a transparent
background. This works on one image or a whole batch, and batches use the same "where to save" dialog.

- It runs fully **offline**, using the [IS-Net](https://github.com/xuebinqin/DIS) model
  (`models/isnet-general-use.onnx`, 170 MB) with Microsoft ONNX Runtime 1.32 on the CPU.
- A typical photo takes about 2–5 s. A 25-megapixel photo takes about 5 s and briefly uses about 1.3 GB of RAM. The
  model is freed from memory after each job.
- If the model or the runtime DLLs are missing, the option is hidden and the rest of Draggy works as before.
- The model is too large for this repository, so it is not checked in. The release zip includes it; when building
  from source, place `isnet-general-use.onnx` in `models/` yourself.

## Tools and editors

Image, audio and video wheels have a **Tools ›** sector, and images and video also have a **More ›** sector. Hover one for a moment and it opens a second wheel. Hover the centre to go back.

| Files | One-drop tools | Editor (**Edit…**) |
|-------|----------------|--------------------|
| Images | Crop… (one exact size for a whole batch: 1080², 1080×1350, 1920×1080, 1080×1920 or custom), Resize… (percent, longest side or exact px), Compress… (strength, max size, format), Rotate, Flip, Enhance, B&W | Crop (free or 1:1, 4:5, 3:2, 4:3, 16:9, 9:16), rotate, flip, exposure, brightness, contrast, saturation, warmth, tint, hue, vignette, 9 filters, text, resize, export to PNG/JPG/WEBP/AVIF/PDF |
| Video | Trim…, Compress… (quality, resolution, H.264/HEVC), Resize…, Speed…, Mute, Rotate, Snapshot | Trim, speed 0.5–4×, centre crop (16:9, 9:16, 1:1…), rotate, flip, colour looks and sliders, captions, volume, fades, normalize, export to MP4/WEBM/MOV/MKV/GIF/MP3 at a chosen resolution and quality |
| Audio | Trim…, Compress… (bitrate, MP3/M4A/Opus), Normalize, Mono, Fade, Trim silence, Speed…, Ringtone (M4R) | Waveform, trim, speed that keeps the pitch, volume, fades, normalize, export |

Outputs get a suffix such as `photo (compressed).jpg` or `clip (edited).mp4`. Originals are never changed. Several files can be edited at once with the same settings. Compress reports how much space it saved, and skips files that wouldn't get smaller.

## Supported conversions

| You drag            | Wheel offers                                   | Engine |
|---------------------|------------------------------------------------|--------|
| Images: png jpg webp svg bmp gif tiff ico heic avif jxl tga psd dds qoi pcx dng cr2 nef arw | Remove BG, PNG, JPG, WEBP, PDF, AVIF · More › GIF, TIFF, BMP, ICO, JXL, TGA | IS-Net AI model; Windows Imaging; ffmpeg; Microsoft Edge (headless) renders SVG |
| Audio: mp3 wav flac m4a aac ogg opus wma aiff m4r amr | MP3, WAV, FLAC, M4A, OGG, OPUS, WMA | ffmpeg |
| Video: mp4 mkv mov avi webm wmv flv m4v mpg ts mts m2ts 3gp ogv vob | MP4, WEBM, MOV, MKV, GIF, MP3 · More › HEVC, AV1, AVI, WMV, M4V, MPG, OGV, FLV | ffmpeg |
| Documents: docx doc rtf odt pdf txt md html | PDF, DOCX, DOC, RTF, ODT, TXT, HTML | Microsoft Word (LibreOffice as a fallback) |
| Spreadsheets: xlsx xls csv ods | XLSX, CSV, PDF, XLS, ODS | Microsoft Excel (LibreOffice as a fallback) |
| Slides: pptx ppt odp | PDF, PPTX, PPT, ODP, PNG (one image per slide) | Microsoft PowerPoint (LibreOffice as a fallback) |

Other details:
- Phone photos are rotated correctly using their EXIF orientation.
- Transparent areas become white in JPG, BMP and PDF.
- ICO files contain sizes from 16 to 256 px.

## Build & run

You don't need an SDK. The build uses the C# compiler that ships with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
.\bin\Draggy.exe
```

Draggy runs in the system tray. Its tray menu has these options:
- **Enabled**: turns the gesture on or off.
- **Only when dragging from Explorer / Desktop**: on by default. Turn it off to open the wheel from any app.
- **Start with Windows**
- **Exit**

To remove Draggy, run **Uninstall.exe** in the Draggy folder. It closes Draggy, turns off *Start with Windows*,
and deletes the files Draggy installed (listed in `uninstall.txt`) plus its settings and log. Anything else you put
in the folder is kept, and your converted files are never touched. `Uninstall.exe /quiet` does the same without
asking.

Requirements:
- Windows 10/11 with .NET Framework 4.x, which is built in.
- ffmpeg for audio, video and WEBP: `winget install Gyan.FFmpeg`
- Microsoft Office or LibreOffice for documents.

## macOS

`mac/` holds a native Swift version of Draggy for macOS 13 or later, on Apple silicon and Intel. Download
`Draggy-1.0.0-macos.dmg` from the latest release and drag Draggy into Applications.

The app isn't notarized (that needs a paid Apple developer account), so macOS blocks it the first time. Open it
once, then go to **System Settings › Privacy & Security** and click **Open Anyway**.

**Start dragging files in Finder, then press Shift.** The wheel opens under the pointer. Draggy lives in the menu bar.

| Engine | What it adds |
|--------|--------------|
| Built in | Images to PNG, JPG, WEBP, HEIC, PDF, GIF, TIFF, BMP, ICO, TGA; MP4, MOV, M4V, HEVC, GIF, M4A, WAV, FLAC, AIFF; documents to PDF, DOCX, DOC, RTF, ODT, TXT, HTML; PDF to images or text |
| macOS 14 or later | Remove BG (Apple Vision, offline) |
| ffmpeg (`brew install ffmpeg`) | MP3, OGG, OPUS, WEBM, MKV, AV1, AVI, WMV, MPG, FLV, AVIF, and most audio tools |
| LibreOffice | Spreadsheets and slides |

The wheel only offers what the engines on your Mac can make. The **Edit…** windows are only on Windows for now. On a
Mac, Crop, Trim, Resize, Compress and Speed ask for their settings in a small dialog.

To remove that warning, join the Apple Developer Program, create a *Developer ID Application* certificate and add
these repository secrets: `MAC_CERT_P12` (the exported .p12, base64), `MAC_CERT_PASSWORD`, `APPLE_ID`,
`APPLE_TEAM_ID` and `APPLE_APP_PASSWORD` (an app-specific password). The next build is then signed and notarized.

To build it, run `bash mac/build.sh` on a Mac with Xcode's command line tools. GitHub Actions
(`.github/workflows/macos.yml`) builds the DMG, converts sample files to every format on the wheel, and drags a file
from Finder onto the wheel.

To remove it, turn off *Open at Login* if you enabled it, quit Draggy from the menu bar and move it to the Trash.

## How it works

- `src/Native.cs`: a global low-level mouse hook. When the left button is held, the mouse moves more than 10 px and
  Shift is down, and the drag started in `explorer.exe`, the wheel opens.
- `src/WheelWindow.cs`: a transparent, topmost window that never takes focus. It acts as an OLE drop target, so
  Explorer's own drag delivers the files to it. It always answers the drop with **Copy**, never Move, so Explorer
  never deletes the original.
- `src/Formats.cs`: lists each file type and the formats it can become.
- `src/Converter.cs`: runs the conversions on a background STA thread: WPF/WIC for images, ffmpeg for media, and
  Office COM or LibreOffice for documents. It only closes Office apps that it started and that have no other
  documents open.

Note: Shift+drag in Explorer normally means "move". If you release **outside** the wheel, Explorer moves the file as
it usually would.

## Author

Made by Hassan Iftikhar · [LinkedIn](https://www.linkedin.com/in/hassaniftikhardev) · [GitHub](https://github.com/mHassan-Iftikhar)

## Website

The landing page in `website/` is a Next.js 16 app (App Router, TypeScript).

```
cd website
npm install
npm run dev      # http://localhost:3000
npm run build
```

To deploy on Vercel, import the repository and set **Root Directory** to `website` (the framework is detected as
Next.js). The Download buttons point to the latest GitHub Release assets: `Draggy-1.0.0-win-x64.zip`, built into
`release/` by `package.ps1`, and `Draggy-1.0.0-macos.dmg`, built by GitHub Actions. Set `NEXT_PUBLIC_DOWNLOAD_URL` or
`NEXT_PUBLIC_MAC_DOWNLOAD_URL` to use different links.