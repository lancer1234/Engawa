<p align="center">
  <strong>繁體中文</strong> · <a href="README.en.md">English</a> · <a href="README.ja.md">日本語</a>
</p>

# Engawa（縁側）
*(formerly RemoteInputBridge)*

**讓 iPhone、iPad、Mac 與 Windows 之間，少一道牆。**

在同一個 Wi-Fi 下，於 Windows 與 iPhone / iPad / Mac 之間雙向原速直傳檔案、照片、影片與無損截圖；支援免掃 QR 區網一鍵授權配對、Mac 全視窗拖曳傳檔，並整合無線鍵盤、120Hz 多指觸控板、多媒體遙控、Xbox / PS4 遊戲手把與 iPhone Duo / iPad 雙欄介面。完整支援繁體中文、English 與日本語（縁側）。

**[App Store 下載（iPhone / iPad / Mac）](https://apps.apple.com/app/remoteinput/id6843201241)** · **[下載 Windows 版](https://github.com/lancer1234/Engawa/releases/latest)** · [官方介紹頁](https://makotolab.tw/projects/engawa/) · [隱私權政策](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/zh/hero-showcase.jpg" alt="Engawa 總覽" width="100%" />
</p>

---

## Mac 桌面版預覽（macOS 14+）

<p align="center">
  <img src="docs/screenshots/zh/mac_01_workspace_light.jpg" alt="Engawa Mac 雙欄工作區與拖曳傳檔" width="100%" />
</p>

<p align="center">
  <img src="docs/screenshots/zh/mac_02_media_dark.jpg" alt="Engawa Mac 媒體遙控" width="48%" />
  <img src="docs/screenshots/zh/mac_03_pairing_light.jpg" alt="Engawa Mac 免掃 QR 一鍵區網配對" width="48%" />
</p>

---

## iPhone / iPhone Duo / iPad 畫面預覽

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/zh/01_sync_light.jpg" alt="同步輸入" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/05_clipboard_light.jpg" alt="檔案與 4K 截圖" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/02_media_dark.jpg" alt="多媒體遙控" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/zh/03_gamepad_dark.jpg" alt="Xbox / PS4 遊戲手把" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/04_trackpad_light.jpg" alt="120Hz 無線多指觸控板" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo 上滑鼠下搖桿" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/zh/01_duo_split_light.jpg" alt="iPhone Duo 跨頁輸入與收檔" width="48%" />
  <img src="docs/screenshots/zh/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo 音樂控制台" width="48%" />
</p>

---

## 核心功能

- **雙向原速檔案直傳（Windows ↔ iPhone / iPad / Mac）**：
  - **Windows → Apple 裝置**：右鍵「Engawa：傳送至手機」或拖曳至浮動視窗，單檔與多檔原速串流並支援一鍵全部儲存與到檔提醒。
  - **Apple 裝置 → Windows**：支援 iPhone / iPad 系統分享選單（App 圖示列「Engawa」與底部操作列「傳送至 Windows」）、App 內多選照片／檔案，以及 **Mac 全視窗 Finder 拖曳傳檔**；透過 `POST /upload` 串流寫入不佔記憶體，並於 Windows 顯示即時收檔通知（支援勿擾模式自訂）。
- **全新 Mac 桌面專屬介面（macOS 14+）**：雙欄工作區整合即時輸入、剪貼簿歷史、多媒體遙控與全視窗拖曳傳檔，移除桌面端不需要的搖桿與觸控板頁面，精簡俐落。
- **免掃 QR 區網一鍵授權配對**：區網自動探索電腦，在設定頁點選電腦名稱並於 Windows 端點選「允許配對」即可安全完成連線（重開機 IP 變更亦可自動修復）；同時保留 **Apple Universal Links（`makotolab.tw/pair`）** 原生相機掃碼配對，Android 掃碼自動開啟區網網頁版。
- **無損截圖同步**：電腦複製圖片（`Ctrl + C`）自動無損同步至 Apple 裝置，保留最近 12 張原圖，一鍵複製或存入相簿。
- **雙向即時輸入與網頁互通**：點擊 Windows 輸入框即可用 iPhone / iPad / Mac 鍵盤或語音聽寫直接打字；Chrome / Edge 按 `Ctrl + Alt + S` 可將網頁一鍵傳至 Safari 開啟。
- **120Hz 觸控板 & 250Hz 滑鼠平滑補間（iPhone / iPad）**：iOS 端以 60–120Hz `CADisplayLink` 同步螢幕更新率採樣，搭配 Windows 端 250Hz 微步進平滑補間，並內建雙指捲動、簡報翻頁與常用快捷鍵。
- **Xbox 360 / PS4 虛擬遊戲手把（iPhone / iPad）**：切換即自動進入橫向全螢幕滿版手把配置與震動回饋，透過 `ViGEmBus` 支援 Steam 與多數 PC 遊戲。
- **多媒體遙控 & 動態島**：跨平台同步顯示專輯封面、進度條與系統音量（Mac / iPhone / iPad 皆可用），iPhone 額外支援動態島即時波形。
- **iPhone Duo 與 iPad 雙螢幕最佳化**：自動對齊 iPhone Duo 實體轉軸並支援 iPad 直橫自適應雙欄佈局，含跨頁輸入收檔、媒體控制台與上觸控板＋下雙搖桿同步模式。

> Windows 端開源免費（支援繁體中文 / English / 日本語介面），亦內建行動網頁版免裝 App 即可同步打字與剪貼簿。Apple 端（iPhone / iPad / Mac）免費下載無廣告，Pro 提供 **7 天免費試用**與**一次買斷（跨裝置通用）**；註：遊戲手把、觸控板與動態島為 iPhone / iPad 專屬功能。

---

## 快速開始（Windows 10 / 11）

1. 前往 [Releases](https://github.com/lancer1234/Engawa/releases/latest) 下載並執行最新 **`RemoteInputBridge-Setup.exe`**（v1.6.3+，自動設定開機自啟、防火牆與 `ViGEmBus` 虛擬手把驅動）。
2. 在 iPhone、iPad 或 Mac 前往 [App Store](https://apps.apple.com/app/remoteinput/id6843201241) 下載 **Engawa**，並連上同一個 Wi-Fi。
3. 在 App「設定 → 區網探索到的電腦」點一下電腦名稱，並於 Windows 彈出視窗按「允許配對」即可連線（或用 **iPhone / Android 原生相機**掃描 QR Code）。

## 隱私邊界

- 檔案、截圖、文字與所有操控指令 100% 透過區域網路點對點直連，不上傳至外部伺服器。
- 密碼輸入框自動略過，不讀取亦不傳輸。

## 從原始碼建置

Windows 端以 C#（.NET Framework 4.8）撰寫，無需額外 SDK：

```powershell
.\build.ps1
```

建置輸出位於 `bin\RemoteInputBridge-Setup.exe` 與 `bin\RemoteInputBridge.exe`。

## 授權

本專案採用 [MIT License](LICENSE) 開源釋出。
