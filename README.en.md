<p align="center">
  <a href="README.md">繁體中文</a> · <strong>English</strong> · <a href="README.ja.md">日本語</a>
</p>

# Engawa (縁側)
*(formerly RemoteInputBridge)*

**Your iPhone, effortlessly extended to Windows.**

Over your local Wi-Fi, Engawa turns your iPhone into a live keyboard, lossless file & 4K screenshot channel, media remote, wireless multi-touch trackpad, and Xbox 360 / PS4 console gamepad for Windows—completely peer-to-peer, with zero cloud storage, ads, or subscriptions. Fully localized in Traditional Chinese, English, and Japanese.

**[Download on App Store](https://apps.apple.com/app/remoteinput/id6843201241)** · **[Download for Windows](https://github.com/lancer1234/RemoteInputBridge/releases/latest)** · [Official Page](https://makotolab.tw/projects/engawa/?lang=en) · [Privacy Policy](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/en/hero-showcase.jpg" alt="Engawa Overview" width="100%" />
</p>

---

## Screenshots

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/en/01_sync_light.jpg" alt="Live Typing" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/05_clipboard_light.jpg" alt="Files and 4K Screenshots" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/02_media_dark.jpg" alt="Media Remote" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/en/03_gamepad_dark.jpg" alt="Xbox and PS4 Gamepad" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/04_trackpad_light.jpg" alt="Wireless Trackpad" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo Trackpad + Gamepad" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/en/01_duo_split_light.jpg" alt="iPhone Duo Split View" width="48%" />
  <img src="docs/screenshots/en/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo Media Console" width="48%" />
</p>

---

## Key Features

- **Lossless Multi-File Drop**: Right-click files (`Engawa: Send to Phone`) or drag-and-drop multiple files to stream directly to iPhone at full original quality, with Save All and lock-screen arrival alerts.
- **Full-Resolution PC Screenshots**: Copy any image on Windows (`Ctrl + C`) to sync the latest 12 lossless screenshots straight to iPhone ready to copy or save to Photos.
- **Live Typing & Link Handoff**: Click any text field on Windows and type or dictate straight from your iPhone keyboard; press `Ctrl + Alt + S` in Chrome/Edge to open the active tab in Safari on iPhone.
- **Native Camera QR Pairing**: Powered by Apple Universal Links (`makotolab.tw/pair`), scanning the Windows QR code from the native iPhone Camera launches and pairs Engawa directly—while Android devices automatically open the built-in local web UI.
- **Wireless Trackpad & Presenter**: Smooth cursor movement, two-finger scroll, right-click, slide navigation, and handy Windows shortcuts.
- **Xbox 360 / PS4 Virtual Gamepad**: Switching to Xbox 360 or PS4 automatically enters full-screen landscape layout with haptics, natively recognized by Steam and PC games via `ViGEmBus`.
- **Media Remote & Dynamic Island**: Live cover art, timeline scrubbing, Windows system volume, and an animated Dynamic Island waveform.
- **Built for iPhone Duo**: Hinge-aligned dual-screen layouts keep every control off the fold—split typing & files, tabletop media deck, and simultaneous Trackpad-above / Gamepad-below handheld mode.

> The Windows app is free and open-source (Traditional Chinese, English, and Japanese) with a built-in mobile web UI. The iOS app is free to download with zero ads, and Engawa Pro offers a **7-day free trial** and a **one-time purchase**.

---

## Quick Start (Windows 10 / 11)

1. Download and run **`RemoteInputBridge-Setup.exe`** from [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) (auto-configures startup, Windows Firewall, and the `ViGEmBus` virtual gamepad driver).
2. Install **Engawa** from the [App Store](https://apps.apple.com/app/remoteinput/id6843201241) on the same Wi-Fi network.
3. Open Engawa for automatic LAN discovery, or scan the QR code on Windows directly with your **iPhone or Android camera**.

## Privacy by Design

- All files, screenshots, keystrokes, and controller inputs travel strictly peer-to-peer over your local Wi-Fi—never uploaded to external servers.
- Password fields are automatically excluded.

## Build from Source

Written in C# (.NET Framework 4.8) with zero external SDK dependencies:

```powershell
.\build.ps1
```

Build outputs are placed in `bin\RemoteInputBridge-Setup.exe` and `bin\RemoteInputBridge.exe`.

## License

Released under the [MIT License](LICENSE).
