<p align="center">
  <a href="README.md">繁體中文</a> · <strong>English</strong> · <a href="README.ja.md">日本語</a>
</p>

# Engawa (縁側)
*(formerly RemoteInputBridge · App Store EN: **Engawa - Windows Sync & Drop**)*

**Your iPhone, iPad, and Mac, effortlessly extended to Windows.**

Over your local Wi-Fi, Engawa lets you stream files, photos, videos, and lossless 4K screenshots both ways between Windows and your iPhone, iPad, or Mac—with zero-QR one-tap LAN pairing, full-window Mac Finder drag-and-drop, live keyboard, 120Hz multi-touch trackpad, media remote, and Xbox 360 / PS4 console gamepad. Completely peer-to-peer, with zero cloud storage, ads, or subscriptions. Fully localized in Traditional Chinese, English, and Japanese.

**[Download on App Store (iPhone / iPad / Mac)](https://apps.apple.com/app/remoteinput/id6843201241)** · **[Download for Windows](https://github.com/lancer1234/Engawa/releases/latest)** · [Official Page](https://makotolab.tw/projects/engawa/?lang=en) · [Privacy Policy](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/en/hero-showcase.jpg" alt="Engawa Overview" width="100%" />
</p>

---

## Mac Desktop Screenshots (macOS 14+)

<p align="center">
  <img src="docs/screenshots/en/mac_01_workspace_light.jpg" alt="Engawa for Mac Dual-Column Workspace and Finder Drag-and-Drop" width="100%" />
</p>

<p align="center">
  <img src="docs/screenshots/en/mac_02_media_dark.jpg" alt="Engawa for Mac Media Remote" width="48%" />
  <img src="docs/screenshots/en/mac_03_pairing_light.jpg" alt="Engawa for Mac Zero-QR One-Tap LAN Pairing" width="48%" />
</p>

---

## iPhone / iPhone Duo / iPad Screenshots

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/en/01_sync_light.jpg" alt="Live Typing" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/05_clipboard_light.jpg" alt="Files and 4K Screenshots" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/02_media_dark.jpg" alt="Media Remote" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/en/03_gamepad_dark.jpg" alt="Xbox and PS4 Gamepad" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/04_trackpad_light.jpg" alt="120Hz Wireless Trackpad" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/en/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo Trackpad + Gamepad" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/en/01_duo_split_light.jpg" alt="iPhone Duo Split View" width="48%" />
  <img src="docs/screenshots/en/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo Media Console" width="48%" />
</p>

---

## Key Features

- **Two-Way Lossless File Drop (Windows ↔ iPhone / iPad / Mac)**:
  - **Windows → Apple devices**: Right-click files (`Engawa: Send to Phone`) or drag-and-drop multiple files to stream at full original quality with Save All and arrival alerts.
  - **Apple devices → Windows**: Send photos, videos, and any files straight back from the iOS Share Sheet (app icon row **Engawa** and bottom Actions row **Send to Windows**), in-app multi-picker, or by **dragging files from Mac Finder anywhere onto the Engawa window**—streamed directly to `POST /upload` with zero memory bloat and Windows arrival notifications.
- **Dedicated Mac Desktop Workspace (macOS 14+)**: A clean dual-column desktop UI combining live typing, clipboard history, media remote, and full-window Finder drag-and-drop—without touch-only Gamepad or Trackpad clutter.
- **Zero-QR One-Tap LAN Pairing**: Tap a discovered Windows PC in Settings and click Approve on Windows to pair securely without scanning a QR code (with automatic IP recovery after reboots). Native camera QR pairing via Apple Universal Links (`makotolab.tw/pair`) is also supported, while Android devices automatically open the built-in local web UI.
- **Full-Resolution PC Screenshots**: Copy any image on Windows (`Ctrl + C`) to sync the latest 12 lossless screenshots straight to your Apple devices ready to copy or save to Photos.
- **Live Typing & Link Handoff**: Click any text field on Windows and type or dictate from your iPhone, iPad, or Mac; press `Ctrl + Alt + S` in Chrome/Edge to open the active tab in Safari.
- **120Hz Trackpad + 250Hz Cursor Smoothing (iPhone / iPad)**: Synchronized 60–120Hz `CADisplayLink` touch sampling paired with 250Hz Windows micro-step interpolation, two-finger scroll, right-click, slide navigation, and handy shortcuts.
- **Xbox 360 / PS4 Virtual Gamepad (iPhone / iPad)**: Switching to Xbox 360 or PS4 automatically enters full-screen landscape layout with haptics, natively recognized by Steam and PC games via `ViGEmBus`.
- **Media Remote & Dynamic Island**: Live cover art, timeline scrubbing, and Windows system volume across Mac, iPhone, and iPad—plus an animated Dynamic Island waveform on iPhone.
- **Built for iPhone Duo & iPad**: Hinge-aligned dual-screen layouts on iPhone Duo and orientation-aware split workspaces on iPad—including split typing & files, tabletop media deck, and simultaneous Trackpad-above / Gamepad-below handheld mode.

> The Windows app is free and open-source (Traditional Chinese, English, and Japanese) with a built-in mobile web UI. The Apple app (iPhone / iPad / Mac) is free to download with zero ads; Engawa Pro offers a **7-day free trial** and a **Universal one-time purchase** across iPhone, iPad, and Mac. *(Note: Gamepad, Trackpad, and Dynamic Island are iPhone / iPad exclusive.)*

---

## Quick Start (Windows 10 / 11)

1. Download and run the latest **`RemoteInputBridge-Setup.exe`** (v1.6.3+) from [Releases](https://github.com/lancer1234/Engawa/releases/latest) (auto-configures startup, Windows Firewall, and the `ViGEmBus` virtual gamepad driver).
2. Install **Engawa - Windows Sync & Drop** from the [App Store](https://apps.apple.com/app/remoteinput/id6843201241) on your iPhone, iPad, or Mac on the same Wi-Fi network.
3. Open Settings in Engawa, tap your discovered Windows PC, and click **Approve** on Windows—or scan the Windows QR code directly with your **iPhone or Android camera**.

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
