# Matrix Rain Desktop Wallpaper (Green & Magenta)

A lightweight, native Windows animated desktop background featuring falling **Matrix-style neon green and occasional electric magenta letters**, built for Windows 10 and Windows 11 (1080p, 1440p, 3440x1440 ultrawide, 4K, and multi-monitor setups).

![Matrix Rain Desktop Wallpaper Preview](docs/preview.png)

## Download & Install (Windows 10 / 11)

1. Download **`MatrixWallpaper-Setup.exe`** (~112 KB) from the **[Latest Release](https://github.com/r00ft0p/matrix-wallpaper/releases/latest)**.
2. Double-click `MatrixWallpaper-Setup.exe` and click **Install** (no Administrator / UAC prompt required).
   - *Note:* Because the binary is not code-signed, Windows SmartScreen may show **"Windows protected your PC"** on first run — click **More info** -> **Run anyway**.
3. The animated wallpaper starts immediately behind your desktop icons!

### What the Installer Sets Up
- Installs cleanly to `%LocalAppData%\MatrixWallpaper`
- Creates Start Menu shortcuts (*Matrix Rain Wallpaper*, *Stop Matrix Wallpaper*, *Uninstall Matrix Rain Wallpaper*) and an optional Desktop shortcut
- Optional **Start with Windows** toggle
- Registers a clean uninstaller in **Windows Settings -> Installed Apps** that stops the animation, restores your original static Windows wallpaper, and removes all files & shortcuts

## Features

- **Luminous Green & Magenta Digital Rain**: Cascading Matrix phosphor green streams mixed with occasional neon magenta streams (~20%) and live magenta anomaly glitch sparks, blazing white-tinted leading glyphs, dynamic in-place glyph mutation, dual-radius additive neon bloom, a slower 3D parallax depth layer, and subtle CRT scanlines.
- **Crisp Typography & Cross-PC Font Fallback**: Combines upright `Cascadia Mono` / `Consolas` letters & digits with horizontally mirrored `MS Gothic` / `Yu Gothic` / `Meiryo` Katakana (automatically falls back to letters & digits if Japanese fonts are not installed).
- **Native Desktop Integration**: Attaches cleanly behind desktop icons (`WorkerW` on Windows 10, Windows 11 23H2, and Windows 11 24H2+), stays out of Alt+Tab and the taskbar, and restores your original wallpaper automatically on exit.
- **Ultra-Lightweight Performance**: Standalone native `.NET Framework 4.8` executable (zero external dependencies) with parallel branchless SWAR additive pixel blitting (~1% CPU, ~85 MB RAM at `3440 x 1440`) and **auto-pause whenever a fullscreen game or video is active**.
- **System Tray Customization**: Right-click the green/magenta **M** icon in your Windows notification area to adjust live (auto-saved to `config.ini`):
  - **Pause / Resume** (or double-click the tray icon)
  - **Magenta Letters**: Subtle (10%), Balanced (20%), Vibrant (35%), 50 / 50 Split
  - **Rain Speed**: Chill, Classic, Fast, Hyper
  - **Rain Density**: Minimal, Balanced, Heavy Storm
  - **Character Style**: Matrix Mix (Letters + Katakana), Letters & Digits Only, Classic Katakana
  - **Color Theme**: Matrix Green & Magenta, Cyber Cyan & Magenta, Classic Pure Green
  - **Frame Rate**: 30 / 45 / 60 FPS
  - **Toggles**: 3D Parallax Depth Layer, Subtle CRT Scanlines, Subtle Cursor Glow on Desktop, Auto-Pause in Fullscreen Apps, Start with Windows

## Building from Source

Requires only Windows 10 or Windows 11 (uses the built-in `.NET Framework 4.8` `csc.exe` compiler — no Visual Studio or SDK install needed):

```powershell
# Build standalone MatrixWallpaper.exe
powershell -ExecutionPolicy Bypass -File build.ps1

# Build single-file installer dist\MatrixWallpaper-Setup.exe
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```

## License

[MIT](LICENSE)
