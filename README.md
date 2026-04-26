# AITextHook

A lightweight Windows desktop tool for reading Japanese text from games and visual novels. Select any region of your screen and AITextHook will continuously scan it with OCR, automatically copying detected text to your clipboard so you can paste it into a dictionary or translation tool.

![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)
![.NET](https://img.shields.io/badge/.NET-8.0-purple)
![Language](https://img.shields.io/badge/language-C%23-green)

---

## Features

- **Drag-to-select** any region of your screen with a visual overlay
- **Continuous scanning** at a configurable interval (default 500 ms)
- **Automatic clipboard copy** whenever new text is detected
- **Change detection** — skips OCR when the screen hasn't changed, keeping CPU usage low
- **Windows.Media.Ocr** — uses the OCR engine built into Windows 10/11, no external model files required
- **Japanese-first**, but supports any language installed on your system
- Always-on-top UI so it stays accessible while you play

---

## Requirements

- **Windows 10** (version 2004 / build 19041) or **Windows 11**
- **.NET 8.0 Runtime** — [download here](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- **Japanese language pack** installed in Windows

### Installing the Japanese language pack

1. Open **Settings** → **Time & Language** → **Language & region**
2. Click **Add a language** and search for **日本語 (Japanese)**
3. Install it — you do **not** need to set it as your display language
4. Wait for the download to complete, then restart the app if it was already running

---

## Building from source

```bash
git clone https://github.com/yourusername/aitexthook.git
cd aitexthook/AITextHook
dotnet build
```

To run directly:

```bash
dotnet run
```

To publish a self-contained executable:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -o ./publish
```

---

## Usage

1. **Launch** `AITextHook.exe`
2. Click **Select Region** — the screen will dim and your cursor becomes a crosshair
3. **Click and drag** a rectangle over the textbox in your game or visual novel
4. Press **Start** — the tool begins scanning the selected area
5. Whenever text is detected, it is automatically **copied to your clipboard**
6. Paste into [Yomitan](https://github.com/themoeway/yomitan), [JL](https://github.com/rampaa/JL), [DeepL](https://www.deepl.com), or any other tool

> **Tip:** You can adjust the **Interval (ms)** field before starting. Lower values (e.g. 200 ms) are more responsive but use more CPU. 500 ms is a good default for most visual novels.

### Re-selecting a region

Click **Select Region** again at any time — if scanning is active it will pause, let you draw a new region, then resume automatically.

---

## How it works

```
PeriodicTimer
    │
    ▼
ScreenCapture.CaptureRegion()   ← GDI+ CopyFromScreen
    │
    ▼
QuickHash()                     ← pixel sampling, skip if unchanged
    │
    ▼
WindowsOcrEngine.RecognizeAsync()  ← Windows.Media.Ocr (Japanese)
    │
    ▼
Clipboard.SetText()             ← only when text changes
```

The captured bitmap is converted to a `SoftwareBitmap` and passed to the Windows built-in OCR engine. Spaces are stripped from the result since Japanese text does not use word spaces.

---

## Project structure

```
AITextHook/
├── Capture/
│   ├── ScreenCapture.cs        # GDI+ screen region capture + pixel hash
│   └── ScanLoop.cs             # PeriodicTimer-driven scan pipeline
├── Ocr/
│   └── WindowsOcrEngine.cs     # Windows.Media.Ocr wrapper
├── Settings/
│   └── AppSettings.cs          # Scan interval, language, change-detection
├── UI/
│   └── RegionSelectorWindow    # Full-screen drag-to-select overlay
├── MainWindow.xaml(.cs)        # Main toolbar UI
└── app.manifest                # PerMonitorV2 DPI awareness
```

---

## Limitations

- **Windows only** — relies on `Windows.Media.Ocr` which is a Windows-exclusive API
- OCR accuracy depends on font size and contrast. If results are poor, try selecting a slightly larger region or adjusting your game's text size/background settings
- Very small or stylised fonts (e.g. handwritten-style VN fonts) may reduce accuracy

---

## License

MIT
