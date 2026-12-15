# ColorFilter

A lightweight Windows desktop utility that automatically switches **Windows Gamma** and **NVIDIA Digital Vibrance / Hue** profiles when you focus a configured game—and restores your original display settings the moment you Alt+Tab out.

Built natively in **C# / .NET 10 (WPF)** with a Windows 11 Fluent UI, event-driven window monitoring, and per-monitor targeting.

<p align="center">
  <img src="docs/ColorFilter.png" alt="ColorFilter UI" width="420" />
</p>

---

## Features

- **Event-Driven Auto-Switching:** Uses Windows' `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND`) instead of polling loops, keeping idle CPU usage near zero.
- **Per-Monitor Filtering:** Detects which display hosts the active game window (`MonitorFromWindow`) and applies color adjustments only to that monitor, leaving secondary displays untouched.
- **NVIDIA & Windows Display Controls:**
  - **Windows GDI (`SetDeviceGammaRamp`):** Brightness, Contrast, and Gamma (works on any GPU).
  - **NVIDIA NVAPI (`nvapi64.dll`):** Digital Vibrance and Hue Angle (automatically falls back to Windows Gamma-only if no NVIDIA GPU is detected).
- **True Hardware Baseline Backup:** Captures your actual Windows gamma ramps and NVIDIA Vibrance/Hue levels at startup and restores them on focus loss, app exit, Windows shutdown, or unexpected crashes.
- **Game Initialization Guard:** Automatically re-applies the active profile 5 seconds after focus to counteract games that overwrite gamma ramps while loading.
- **Live Preview & Profile Management:** Create, edit, and delete per-game profiles with real-time slider preview, plus a built-in running process picker (`Detect .exe`) and file browser.
- **System Tray Daemon:** Single-instance background app with tray status badge, optional minimize-to-tray, and user-level auto-start with Windows (`--minimized`, no administrator rights required).
- **Automatic Updates:** Powered by [Velopack](https://velopack.io/) with background delta updates directly from GitHub Releases.

---

## Installation

### Option 1: Windows Installer (Recommended)

1. Open the **[Releases](https://github.com/alessandrofalc0ne/ColorFilter/releases)** page.
2. Download **`ColorFilter-win-Setup.exe`** from the latest release.
3. Run the installer. It installs per-user in `%LocalAppData%\ColorFilter` without requiring administrator privileges and enables automatic updates.

### Option 2: Portable Version

1. Download **`ColorFilter-win-Portable.zip`** from the **[Releases](https://github.com/alessandrofalc0ne/ColorFilter/releases)** page.
2. Extract the archive to any folder and run **`ColorFilter.exe`**.

> **Windows SmartScreen Note:** Because this is an independent open-source release without a commercial code-signing certificate, Windows SmartScreen may display an *"Unknown publisher"* prompt on first launch. Click **More info → Run anyway**, or inspect the source code and build it yourself below.

---

## Requirements

- **OS:** Windows 10 or Windows 11 (64-bit / `win-x64`)
- **Runtime:** None required for pre-built releases (shipped as self-contained .NET 10 builds)
- **GPU:** Any display adapter for Brightness/Contrast/Gamma; NVIDIA GPU with standard drivers (`nvapi64.dll`) for Digital Vibrance and Hue Angle

---

## Usage

1. Launch **ColorFilter** (it runs in the System Tray when minimized).
2. Click **+ New** to create a game profile, or select an existing one.
3. Click **Detect .exe** to pick a running game executable from the list (or browse for its `.exe` file).
4. Adjust **Brightness**, **Contrast**, **Gamma**, **Digital Vibrance**, and **Hue Angle**. Use **Test Selected Profile** to preview changes live on your displays.
5. Keep **Auto-switch** enabled: focusing the game applies the profile on the game's monitor, and switching away restores your baseline desktop colors.

Configuration is stored atomically in `%AppData%\ColorFilter\config.json` and is preserved across updates.

---

## Anti-Cheat Compatibility & Safety

ColorFilter is designed to be **non-invasive** and operates exclusively through standard operating system and GPU driver display APIs:

- **No DLL injection, code hooking, or overlays** inside game processes.
- **No game memory reading or writing.**
- **Minimal process inspection:** Only queries the executable filename of the focused window via `OpenProcess` with `PROCESS_QUERY_LIMITED_INFORMATION` and `QueryFullProcessImageName` (never opens full process handles or reads module memory).
- **Hardware-level color adjustment only:** Uses standard Windows GDI (`SetDeviceGammaRamp`) and NVIDIA driver calls (`nvapi64.dll`), similar to adjusting settings manually in the NVIDIA Control Panel.
- **Full source transparency:** All source code is publicly auditable in this repository.

*Note: While these mechanisms are standard for display utilities and avoid invasive game interactions, no third-party tool can make absolute guarantees about every future anti-cheat policy. Use at your own discretion.*

---

## Building from Source

### Prerequisites

- Windows (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Clone & Build

```powershell
git clone [https://github.com/alessandrofalc0ne/ColorFilter.git](https://github.com/alessandrofalc0ne/ColorFilter.git)
cd ColorFilter

# Run in Debug mode
dotnet run --project ColorFilter.App/ColorFilter.App.csproj

# Publish standalone Release build (win-x64)
dotnet publish ColorFilter.App/ColorFilter.App.csproj -c Release -r win-x64 --self-contained true -o ./publish/win-x64
```

### Project Structure

```text
├── ColorFilter.Playground/    # Core engine (NVAPI, Windows GDI Gamma, WinEventHook, Config)
├── ColorFilter.App/           # WPF Fluent UI, MVVM ViewModels, System Tray & Velopack updater
└── .github/workflows/         # Automated CI/CD build and Velopack GitHub Release workflow
```

---

## License

This project is licensed under the MIT License — see the [LICENSE](LICENSE) file for details.