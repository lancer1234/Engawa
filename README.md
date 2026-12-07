<p align="center">
  <strong>繁體中文</strong> · <a href="README.en.md">English</a> · <a href="README.ja.md">日本語</a>
</p>

# Engawa（縁側）
*(formerly RemoteInputBridge)*

**讓 iPhone 與 Windows 之間，少一道牆。**

在同一個 Wi-Fi 下，將 Windows 檔案與無損截圖直接傳到 iPhone，並順手接管鍵盤、多指觸控板、多媒體遙控、Xbox / PS4 遊戲手把與 iPhone Duo 轉軸雙螢幕。完整支援繁體中文、English 與日本語（縁側）。

**[App Store 下載 iOS 版](https://apps.apple.com/app/remoteinput/id6843201241)** · **[下載 Windows 版](https://github.com/lancer1234/RemoteInputBridge/releases/latest)** · [官方介紹頁](https://makotolab.tw/projects/engawa/) · [隱私權政策](https://makotolab.tw/privacy/)

<p align="center">
  <img src="docs/screenshots/zh/hero-showcase.jpg" alt="Engawa 總覽" width="100%" />
</p>

---

## 畫面預覽

<table>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/zh/01_sync_light.jpg" alt="同步輸入" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/05_clipboard_light.jpg" alt="檔案與 4K 截圖" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/02_media_dark.jpg" alt="多媒體遙控" /></td>
  </tr>
  <tr>
    <td align="center" width="33%"><img src="docs/screenshots/zh/03_gamepad_dark.jpg" alt="Xbox / PS4 遊戲手把" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/04_trackpad_light.jpg" alt="無線多指觸控板" /></td>
    <td align="center" width="33%"><img src="docs/screenshots/zh/04_duo_dual_gamepad_dark.jpg" alt="iPhone Duo 上滑鼠下搖桿" /></td>
  </tr>
</table>

<p align="center">
  <img src="docs/screenshots/zh/01_duo_split_light.jpg" alt="iPhone Duo 跨頁輸入與收檔" width="48%" />
  <img src="docs/screenshots/zh/02_duo_media_tabletop_dark.jpg" alt="iPhone Duo 音樂控制台" width="48%" />
</p>

---

## 核心功能

- **多檔無線快傳**：Windows 右鍵「Engawa：傳送至手機」或拖曳至浮動視窗，單檔與多檔原速串流至 iPhone，並支援一鍵全部儲存與鎖定畫面到檔提醒。
- **無損截圖同步**：電腦複製圖片自動無損同步至 iPhone，保留最近 12 張原圖，一鍵複製或存入相簿。
- **雙向即時輸入與網頁互通**：點擊 Windows 輸入框即可用 iPhone 鍵盤或語音聽寫直接打字；電腦網頁連結也能一鍵傳至 Safari 開啟。
- **原生相機 QR Code 一掃即連**：支援 Apple Universal Links（`makotolab.tw/pair`），用 iPhone 相機掃碼直接喚起 Engawa 配對；Android 手機掃碼自動跳轉區網網頁版。
- **無線觸控板 & 簡報遙控**：流暢多指游標操作、雙指捲動、簡報翻頁與常用電腦快捷鍵。
- **Xbox 360 / PS4 虛擬遊戲手把**：切換即自動進入橫向全螢幕滿版手把配置與震動回饋，支援 Steam 與多數 PC 遊戲。
- **多媒體遙控 & 動態島**：即時顯示專輯封面、進度條、系統音量與動態島即時波形。
- **專為 iPhone Duo 打造**：自動對齊實體轉軸，支援跨頁輸入與收檔、專屬媒體控制台、以及上觸控板＋下雙搖桿同步掌機模式。

> Windows 端開源免費（支援繁體中文 / English / 日本語介面），亦內建行動網頁版免裝 App 即可同步打字與剪貼簿。iOS 版免費下載無廣告，Pro 提供 **7 天免費試用**與**一次買斷**。

---

## 快速開始（Windows 10 / 11）

1. 前往 [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) 下載並執行 **`RemoteInputBridge-Setup.exe`**（自動設定開機自啟、防火牆與 `ViGEmBus` 虛擬手把驅動）。
2. 在 iPhone 前往 [App Store](https://apps.apple.com/app/remoteinput/id6843201241) 下載 **Engawa**，並連上同一個 Wi-Fi。
3. 開啟 App 自動探索配對，或直接用 **iPhone / Android 原生相機**掃描 Windows 視窗 QR Code 即可連線。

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
