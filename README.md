# RemoteInputBridge

**跨平台傳輸從沒那麼簡單過——右鍵／拖曳多檔秒傳手機，並用手機打字或語音聽寫即時同步到 Windows！**

由 [MAKOTO LAB](https://makotolab.tw/) 開發的輕量 Windows × iOS 跨裝置橋接工具。Windows 端對檔案按右鍵「傳送到手機」或一次拖曳多檔進系統列浮動視窗即可不限大小無線串流給 iPhone、複製圖片無損原圖同步；同時讓您在電腦點擊任意輸入框時，直接用手機鍵盤或語音聽寫即時打字回傳電腦。

**[下載 Windows 安裝檔 (v1.4.9)](https://github.com/lancer1234/RemoteInputBridge/releases/tag/v1.4.9)** · [所有版本 Releases](https://github.com/lancer1234/RemoteInputBridge/releases) · [官方介紹頁](https://makotolab.tw/projects/remote-input-bridge/) · [隱私權聲明](https://makotolab.tw/privacy/)

---

## 兩大使用方式

### 1. 零門檻、免裝 App（手機瀏覽器即開即用）
- **任何手機都能用**（iPhone / Android 皆支援）。
- Windows 端安裝並啟動 `RemoteInputBridge` 後，用手機瀏覽器開啟視窗顯示的區網網址（或掃碼配對）。
- **同步輸入**：電腦點擊任意輸入框（Chrome、記事本、LINE、ChatGPT、VS Code 等），手機端即時帶入內容，打字與聽寫直接同步寫入電腦（支援各種中文輸入法開啟狀態不亂碼）。
- **Windows 剪貼簿同步**：在 Windows 按 `Ctrl + C` 複製任何文字，手機端「Windows 剪貼簿」分頁立即顯示歷史清單，點一下即可複製到手機。

### 2. 選配 iOS 原生 App（免費下載 · 單次買斷 Pro，無廣告）
> *iOS 版 App 準備於 App Store 上架中（支援 iPhone / iPad / iPhone Duo）。*

免費下載即可使用區網自動探索、即時打字與基礎剪貼簿；單次買斷 Pro 可額外解鎖：
- **區網多檔快傳 & 無損截圖同步**：Windows 右鍵選單「傳送到手機」或點擊系統列開啟拖曳框，一次拖曳多檔與網頁連結傳給手機（大檔串流不限大小）；電腦複製的圖片以無損原圖同步並一鍵存入相簿。
- **動態島（Live Activity）& 背景喚醒推播**：鎖定畫面與動態島即時顯示電腦輸入框與傳檔狀態，按 **`Ctrl + Alt + P`** 或傳檔時自動推播喚醒手機。
- **多媒體遙控器**：即時顯示電腦播放封面、進度條拖曳、上下首與系統音量控制。
- **Xbox 360 / PS4 虛擬手把、無線觸控板 & 簡報遙控**：支援雙類比搖桿震動回饋、Steam 辨識、單雙指觸控手勢與簡報翻頁。
- **20 筆剪貼簿歷史 & 控制中心快捷鍵**：完整保留最近 20 筆文字與 12 張截圖，支援 Bonjour 自動配對與 iPhone 動作按鈕快速啟動。

---

## 安裝與快速開始（Windows 10 / 11 x64）

1. 前往 [Releases](https://github.com/lancer1234/RemoteInputBridge/releases/latest) 下載最新版 **`RemoteInputBridge-Setup.exe`**（單檔安裝精靈，約 6.1 MB，無須解壓縮）。
   *(若偏好綠色免安裝版，亦可改下載同頁面的 `RemoteInputBridge-win64.zip`。)*
2. 執行 **`RemoteInputBridge-Setup.exe`**，預設已勾選：
   - **登入 Windows 時自動啟動**（縮到右下角工具列背景待命，依系統語系自動顯示繁中／英文）
   - **自動放行 Windows 防火牆**（允許 TCP `19845` 與 UDP `19846` 區網探索與連線，僅此步會提示一次管理員確認）
   - **安裝虛擬遊戲手把驅動**（內嵌官方簽章版 `ViGEmBus`，為 iOS App Pro 版 Xbox 360 / PS4 手把功能預作準備）
3. 點擊「**安裝並啟動**」，程式會自動完成安裝、建立開始功能表捷徑並開啟主視窗。
4. 確保手機與電腦連在**同一個 Wi-Fi 區域網路**，用手機開啟顯示的網址或以 iOS App 掃描 QR Code 即可開始使用。
5. 日後主視窗內點選「**檢查更新**」即可一鍵自動下載安裝包原地升級；如需移除，可至 Windows「設定 → 應用程式 → 已安裝的應用程式」找到 **RemoteInputBridge — MAKOTO LAB** 一鍵乾淨解除安裝。

---

## 隱私與安全性透明承諾

- **所有文字與剪貼簿內容 100% 走區域網路點對點傳輸**：您在手機輸入的每個字、語音聽寫結果，以及 Windows 複製的剪貼簿內容，皆僅透過您的區域網路（WebSocket + 隨機配對 Token 驗證）在您的電腦與手機間直連傳輸，**絕不上傳任何外部伺服器**。
- **無狀態推播中繼站**：選配 iOS 版 App 的背景推播與動態島功能時，中繼站僅無狀態轉發 Apple 推播權杖與目前聚焦的視窗／欄位名稱（例如 `Chrome · 搜尋`），**絕不接收、記錄或保存任何使用者輸入的文字內容**。
- **密碼欄位保護**：自動略過密碼輸入框，不讀取亦不外傳密碼欄位內容。

---

## 從原始碼建置

本專案 Windows 端使用純 C#（Windows 內建 `.NET Framework 4.8`）撰寫，無需安裝額外 SDK：

```powershell
.\build.ps1
```

建置完成後輸出位於 `bin\RemoteInputBridge-Setup.exe` 與 `bin\RemoteInputBridge.exe`。

## 授權

本專案採用 [MIT License](LICENSE) 開源釋出。
