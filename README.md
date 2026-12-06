# RemoteInputBridge

**跨平台傳輸，從沒那麼簡單過。**

在同一個 Wi-Fi 下，將 Windows 檔案與截圖直接傳到 iPhone，並順手接管鍵盤、觸控板、多媒體與遊戲手把。

**[App Store 下載 iOS 版](https://apps.apple.com/app/remoteinput/id6843201241)** · **[下載 Windows 版](https://github.com/lancer1234/RemoteInputBridge/releases/latest)** · [官方介紹頁](https://makotolab.tw/projects/remote-input-bridge/) · [隱私權政策](https://makotolab.tw/privacy/)

---

## 核心功能

- **多檔無線快傳**：Windows 右鍵「傳送到手機」或拖曳至浮動視窗，單檔與多檔原速串流至 iPhone，並支援一鍵批次儲存與到檔通知。
- **無損截圖同步**：電腦複製圖片自動無損同步至 iPhone，一鍵複製或存入相簿。
- **雙向即時輸入與網頁互通**：點擊 Windows 輸入框即可用 iPhone 鍵盤或語音聽寫直接打字；電腦網頁連結也能一鍵傳至 Safari 開啟。
- **無線觸控板 & 簡報遙控**：流暢多指游標操作、雙指捲動、簡報翻頁與常用電腦快捷鍵。
- **Xbox 360 / PS4 虛擬遊戲手把**：橫握展開全螢幕手把配置與震動回饋，支援 Steam 與多數 PC 遊戲。
- **多媒體遙控 & 動態島**：即時顯示專輯封面、進度條與系統音量；動態島與鎖定畫面同步顯示輸入、播放與傳檔狀態。

> Windows 端開源免費，亦內建行動網頁版免裝 App 即可同步打字與剪貼簿。iOS 版免費下載無廣告，Pro 提供 **7 天免費試用**與**一次買斷**。

---

## 快速開始（Windows 10 / 11）

1. 前往 [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) 下載並執行 **`RemoteInputBridge-Setup.exe`**。
2. 在 iPhone 前往 [App Store](https://apps.apple.com/app/remoteinput/id6843201241) 下載 **RemoteInput**，並連上同一個 Wi-Fi。
3. 開啟 App 自動探索配對（或掃描視窗 QR Code），即可開始使用。

---

## 隱私邊界

- 檔案、截圖、文字與所有操控指令 100% 透過區域網路點對點直連，不上傳至外部伺服器。
- 密碼輸入框自動略過，不讀取亦不傳輸。
- 背景推播與動態島更新僅透過無狀態中繼轉發 Apple 推播權杖與精簡狀態，不留存任何文字或檔案本體。

---

## 從原始碼建置

Windows 端以 C#（.NET Framework 4.8）撰寫，無需額外 SDK：

```powershell
.\build.ps1
```

建置輸出位於 `bin\RemoteInputBridge-Setup.exe` 與 `bin\RemoteInputBridge.exe`。

## 授權

本專案採用 [MIT License](LICENSE) 開源釋出。
