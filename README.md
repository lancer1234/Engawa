# RemoteInputBridge

**用手機打字或語音聽寫，低延遲即時同步到 Windows 輸入框與剪貼簿！**

由 [MAKOTO LAB](https://makotolab.tw/) 開發的輕量 Windows 跨裝置輸入橋接工具。讓您在電腦上點擊任意輸入框時，能直接用手機鍵盤、滑動輸入或語音聽寫即時打字回傳電腦，並隨時將電腦複製的文字一鍵同步到手機上。

**[下載 Windows 最新版 (v1.1.0)](https://github.com/lancer1234/RemoteInputBridge/releases/tag/v1.1.0)** · [隱私權聲明](https://makotolab.tw/privacy/)

---

## 兩大使用方式

### 1. 零門檻、免裝 App（手機瀏覽器即開即用）
- **任何手機都能用**（iPhone / Android 皆支援）。
- Windows 端解壓縮執行 `RemoteInputBridge.exe` 後，用手機瀏覽器開啟視窗顯示的區網網址（或掃碼配對）。
- **同步輸入**：電腦點擊任意輸入框（Chrome、記事本、LINE、ChatGPT、VS Code 等），手機端即時帶入內容，打字與聽寫直接同步寫入電腦（支援各種中文輸入法開啟狀態不亂碼）。
- **Windows 剪貼簿同步**：在 Windows 按 `Ctrl + C` 複製任何文字，手機端「Windows 剪貼簿」分頁立即顯示歷史清單，點一下即可複製到手機。

### 2. 選配 iOS 原生伴侶 App（解鎖完整生態系體驗）
> *iOS App 準備於 App Store 上架中（即將公開下載連結）。*

搭配 iOS 原生伴侶 App 可額外解鎖：
- **動態島（Live Activity）即時同步**：鎖定畫面與動態島即時顯示目前電腦聚焦的應用程式與欄位名稱，點一下秒開輸入畫面。
- **背景喚醒推播**：在 Windows 按 **`Ctrl + Alt + P`**（或點「測試推播」），即可喚醒手機一鍵進入編輯模式。
- **QR Code 一秒配對**：內建相機掃碼，自動記憶配對碼與推播憑證。

---

## 快速開始（Windows 10 / 11 x64）

1. 前往 [Releases](https://github.com/lancer1234/RemoteInputBridge/releases) 下載 **`RemoteInputBridge-win64.zip`**。
2. 完整解壓縮後，執行 **`RemoteInputBridge.exe`**（建議維持 `web/` 資料夾於同層目錄）。
3. 確保手機與電腦連在**同一個 Wi-Fi 區域網路**，用手機開啟顯示的網址即可開始使用。
   - 若手機無法連線，請確認 Windows Defender 防火牆已允許連線（或以系統管理員權限在 PowerShell 執行下方指令放行 TCP `19845` 連接埠）：
     ```powershell
     netsh advfirewall firewall add rule name="RemoteInputBridge" dir=in action=allow protocol=TCP localport=19845
     ```
4. 點擊視窗右上角 `×` 會縮小至**右下角系統工具列**繼續背景運作（左鍵點擊可開關視窗，右鍵可選「清空剪貼簿紀錄」或「結束」）。

---

## 隱私與安全性透明承諾

- **所有文字與剪貼簿內容 100% 走區域網路點對點傳輸**：您在手機輸入的每個字、語音聽寫結果，以及 Windows 複製的剪貼簿內容，皆僅透過您的區域網路（WebSocket + 隨機配對 Token 驗證）在您的電腦與手機間直連傳輸，**絕不上傳任何外部伺服器**。
- **無狀態推播中繼站**：選配 iOS 伴侶 App 的背景推播與動態島功能時，中繼站僅無狀態轉發 Apple 推播權杖與目前聚焦的視窗／欄位名稱（例如 `Chrome · 搜尋`），**絕不接收、記錄或保存任何使用者輸入的文字內容**。
- **密碼欄位保護**：自動略過密碼輸入框，不讀取亦不外傳密碼欄位內容。

---

## 從原始碼建置

本專案 Windows 端使用純 C#（Windows 內建 `.NET Framework 4.8`）撰寫，無需安裝額外 SDK：

```powershell
.\build.ps1
```

建置完成後輸出位於 `bin\RemoteInputBridge.exe`。

## 授權

本專案採用 [MIT License](LICENSE) 開源釋出。
