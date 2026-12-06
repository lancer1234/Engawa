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

1. 前往 [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) 下載並執行 **`RemoteInputBridge-Setup.exe`**（自動設定開機自啟、防火牆與虛擬手把驅動；若跳出 Windows SmartScreen 提示，點「其他資訊 → 仍要執行」即可）。
2. 在 iPhone 前往 [App Store](https://apps.apple.com/app/remoteinput/id6843201241) 下載 **RemoteInput**，並連上同一個 Wi-Fi。
3. 開啟 App 自動探索配對，或用 iPhone 相機掃描 Windows 視窗 QR Code 即可連線；Android 或其他手機也能直接用瀏覽器開啟視窗顯示的區網網址免裝 App 使用。

---

## 使用教學

### 1. 傳送檔案、截圖與網頁到手機
- **拖曳多檔快傳**：點一下 Windows 右下角系統列的 RemoteInputBridge 圖示開啟浮動視窗，將單個或多個檔案直接拖曳進去即可原速串流給手機（大檔不限大小）。
- **檔案總管右鍵傳送**：對檔案按右鍵（Windows 11 點「顯示其他選項」）→「**RemoteInputBridge：傳送至手機**」。
- **傳送目前網頁**：在 Chrome / Edge 瀏覽網頁時按 **`Ctrl + Alt + S`**，或拖曳網址列左側圖示進拖曳框；也可載入專案內的 `chrome-extension/` 資料夾在 Chrome 右鍵一鍵傳送。
- **無損截圖同步**：在電腦按 `Ctrl + C` 複製圖片或截圖，手機端自動無損同步，可一鍵複製或存入相簿。

### 2. 用手機打字與喚醒
- 在電腦點擊任意輸入框（瀏覽器、LINE、記事本、VS Code 等），手機會即時同步焦點並可直接用手機鍵盤／語音聽寫輸入。
- 若 iPhone 鎖屏休眠，在電腦按 **`Ctrl + Alt + P`** 可發送推播喚醒手機進入輸入；傳檔給休眠中的手機也會自動推播提醒。

### 3. 觸控板、多媒體遙控與遊戲手把（Pro）
- **觸控板 & 簡報**：單指移動與點擊、雙指右鍵與捲動，支援簡報上下頁切換。
- **多媒體遙控**：即時同步電腦播放封面，支援拖曳進度條、上下首與系統音量調整。
- **Xbox 360 / PS4 虛擬手把**：將 iPhone **橫握**即可展開全螢幕手把配置（安裝精靈已內建 `ViGEmBus` 驅動，Steam 可直接辨識）。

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
