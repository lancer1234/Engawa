using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace RemoteInputBridge {
  public sealed class BridgeApp : Form {
    [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KeyboardInput keyboard; [FieldOffset(0)] public MouseInput mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputUnion data; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern uint GetClipboardSequenceNumber();
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string AppID);
    [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)] static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalFree(IntPtr hMem);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint uPeriod);

    const int Port = 19845;
    const string AppVersion = "1.6.4";
    const string ToastAumid = "MAKOTOLAB.Engawa";
    const int PushHotkeyId = 0x5249;
    const int ShareUrlHotkeyId = 0x524A;
    const int WM_CLIPBOARDUPDATE = 0x031D;
    const int MaxClipboardItems = 20;

    static readonly bool IsZh = CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    static readonly bool IsJa = CultureInfo.CurrentUICulture.Name.StartsWith("ja", StringComparison.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> JaMap = new Dictionary<string, string> {
      { "○ Waiting for phone...", "○ スマホの接続を待機中…" },
      { "Focused: Click any text box on Windows to sync", "フォーカス中：Windowsの任意の入力欄をクリックすると同期します" },
      { "Local URL (open in any mobile browser)", "ローカルURL（モバイルブラウザからも開けます）" },
      { "Copy URL", "URLをコピー" },
      { "Copied pairing URL to clipboard.", "接続URLをクリップボードにコピーしました。" },
      { "Drag files or URLs here (or click the tray icon) to send to phone", "ファイルやURLをここにドラッグ（またはトレイアイコンをクリック）でスマホへ送信" },
      { "Send File", "ファイル送信" },
      { "Choose files to send", "スマホへ送信するファイルを選択" },
      { "Refresh IP", "IPを更新" },
      { "Updates", "更新を確認" },
      { "More ▾", "詳細 ▾" },
      { "Less ▴", "閉じる ▴" },
      { "Test Push", "通知テスト" },
      { "Reload APNs", "APNs再読込" },
      { "Reset Token", "コード再生成" },
      { "Show Window", "ウィンドウを表示" },
      { "Send Active Webpage (Ctrl+Alt+S)", "現在のWebページを送信 (Ctrl+Alt+S)" },
      { "Send File to Phone...", "ファイルをスマホへ送信…" },
      { "Choose a file to send to your phone", "スマホへ送信するファイルを選択" },
      { "Send Test Push", "APNsテスト通知を送信" },
      { "Clear Clipboard History", "クリップボード履歴を消去" },
      { "Cleared synced Windows clipboard history.", "同期済みのWindowsクリップボード履歴を消去しました。" },
      { "Quit", "終了" },
      { "Virtual Gamepad Driver (ViGEmBus): Installed (Xbox 360 / DualShock 4)", "仮想ゲームパッドドライバ (ViGEmBus)：インストール済み (Xbox 360 / DualShock 4)" },
      { "Virtual Gamepad Driver (ViGEmBus): Not installed (keyboard fallback active)", "仮想ゲームパッドドライバ (ViGEmBus)：未インストール（キーボード代替モード）" },
      { "Tip: Press Ctrl + Alt + P to send a wake notification to your paired iPhone.", "ヒント：Ctrl + Alt + P でペアリング済みiPhoneへ起動通知を送れます。" },
      { "New item from PC", "PCからの新しい共有" },
      { "Background share push failed: ", "バックグラウンド送信通知に失敗：" },
      { "File from PC", "PCからファイルを受信" },
      { "Link from PC", "PCからリンクを受信" },
      { "Tap to view & save", "タップして表示・保存" },
      { "Focused: {0} · {1} ({2} chars)", "フォーカス中：{0} · {1}（{2}文字）" },
      { "Focused text field: None", "フォーカス中の入力欄：なし" },
      { "Text Field", "入力欄" },
      { "Waiting for PC text field", "PCの入力欄を待機中" },
      { "Push Relay Ready", "Push Relay 準備完了" },
      { "Local APNs Ready", "ローカル APNs 準備完了" },
      { "APNs Not Configured", "APNs 未設定" },
      { "No DeviceToken", "DeviceToken なし" },
      { "No LiveActivity", "LiveActivity なし" },
      { "Download complete. Restarting to apply update...", "ダウンロード完了。再起動して更新を適用します…" },
      { "Push failed: APNs is not configured.", "通知失敗：APNs が未設定です。" },
      { "Push failed: No DeviceToken yet. Connect your iPhone app once first.", "通知失敗：DeviceToken 未登録です。先にiPhoneアプリで一度接続してください。" },
      { "Tap to type: ", "タップして入力：" },
      { "Test push succeeded! Tap to open the sync editor.", "テスト通知に成功しました！タップして入力画面を開きます。" },
      { "Sent APNs wake notification!", "APNs テスト通知を送信しました！" },
      { "Note: Firewall rule not detected. If phone cannot connect, run as Administrator:", "注意：ファイアウォール規則が見つかりません。接続できない場合は管理者として実行してください：" },
      { "Sent webpage to phone: ", "Webページをスマホへ送信しました：" },
      { "No active browser URL detected. Focus Chrome / Edge and press Ctrl+Alt+S.", "ブラウザのURLを検出できませんでした。Chrome / Edge にフォーカスして Ctrl+Alt+S を押してください。" }
    };
    static string L(string zh, string en) {
      if (IsZh) return zh;
      if (IsJa) {
        string ja;
        if (JaMap.TryGetValue(en, out ja)) return ja;
      }
      return en;
    }
    static string L(string zh, string en, string ja) { return IsZh ? zh : (IsJa ? ja : en); }

    string pairingToken;
    string receiveFolder = "";
    readonly Label lblReceiveFolder = new Label();
    readonly UiaWatcher uia = new UiaWatcher();
    readonly MediaController media = new MediaController();
    readonly GamepadBridge gamepad = new GamepadBridge();
    WsServer ws;
    LanDiscoveryResponder discovery;
    readonly ApnsSender apns = new ApnsSender();
    readonly ApnsConfig apnsCfg = new ApnsConfig();
    readonly NotifyIcon tray = new NotifyIcon();
    Icon baseTrayIcon;
    Icon badgeTrayIcon;
    DropZoneForm dropZone;
    ReceiveBannerForm receiveBanner;
    readonly Label lblClients = new Label();
    readonly Label lblFocus = new Label();
    readonly Label lblApns = new Label();
    readonly TextBox txtUrl = new TextBox();
    readonly TextBox txtLog = new TextBox();
    readonly PictureBox picQr = new PictureBox();
    Panel advPanel;
    bool advExpanded;
    readonly List<string> clipboardItems = new List<string>();
    readonly System.Windows.Forms.Timer suppressClearTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer restoreClipboardTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer clipPollTimer = new System.Windows.Forms.Timer();
    bool hasClipboardBackup;
    string pasteBackupText;
    Image pasteBackupImage;
    StringCollection pasteBackupFiles;
    string lastClipboardImageDataUrl = "";
    string lastClipboardImageUrl = "";
    int lastClipboardImageW, lastClipboardImageH;
    uint lastClipboardSeq;
    sealed class PendingShareItem {
      public WsServer.SharedFileEntry FileEntry;
      public string Url;
      public string Title;
      public DateTime CreatedUtc;
    }
    readonly List<PendingShareItem> pendingShares = new List<PendingShareItem>();
    readonly object pendingSharesLock = new object();
    System.Threading.Timer sharePushDebounceTimer;
    int pendingPushBatchCount;
    string pendingPushFirstLabel = "";
    string pendingPushFirstId = "";
    readonly string initialSendTarget;
    uint pendingEmptySeq;
    sealed class PendingLiveActivityState {
      public string Mode = "input";
      public string AppName = "";
      public string FieldName = "";
      public string MediaTitle;
      public string MediaArtist;
      public bool? IsPlaying;
      public bool? IsLive;
      public string MediaArtBase64;
      public double? PositionSec;
      public double? DurationSec;
      public string ShareTitle;
      public string ShareSubtitle;
      public bool? ShareIsFile;
      public string Signature = "";
    }
    readonly object liveActivityLock = new object();
    System.Threading.Timer liveActivityDebounceTimer;
    PendingLiveActivityState pendingLaState;
    string lastPushedLaSignature = null;
    volatile bool suppressClipboard;
    FocusFieldInfo lastEditableFocus;

    static string StatePath {
      get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bridge_state.json"); }
    }

    public BridgeApp() : this(null) { }

    public BridgeApp(string initialSendTarget) {
      this.initialSendTarget = initialSendTarget;
      LoadState();

      string uiFontName = IsZh ? "Microsoft JhengHei UI" : (IsJa ? "Yu Gothic UI" : "Segoe UI");
      Text = L("Engawa · 手機無線輸入與傳檔", "Engawa · Wireless Input & Share", "縁側 (Engawa) · ワイヤレス入力＆ファイル共有");
      ClientSize = new Size(620, 316);
      FormBorderStyle = FormBorderStyle.FixedSingle;
      MaximizeBox = false;
      StartPosition = FormStartPosition.CenterScreen;
      BackColor = Color.FromArgb(20, 21, 26);
      ForeColor = Color.FromArgb(242, 242, 247);
      Font = new Font(uiFontName, 9.5f);
      AllowDrop = true;
      DragEnter += delegate(object s, DragEventArgs e) {
        if (HasSupportedDropData(e.Data)) {
          e.Effect = ChooseDropEffect(e.AllowedEffect);
        }
      };
      DragDrop += delegate(object s, DragEventArgs e) {
        var targets = ExtractDroppedTargets(e.Data);
        foreach (var t in targets) ShareTargetToPhone(t);
      };

      suppressClearTimer.Interval = 180;
      suppressClearTimer.Tick += delegate {
        suppressClearTimer.Stop();
        lastClipboardSeq = GetClipboardSequenceNumber();
        suppressClipboard = false;
      };

      restoreClipboardTimer.Interval = 3000;
      restoreClipboardTimer.Tick += delegate {
        restoreClipboardTimer.Stop();
        if (!hasClipboardBackup) return;
        try {
          suppressClearTimer.Stop();
          suppressClipboard = true;
          if (pasteBackupText != null) {
            Clipboard.SetDataObject(pasteBackupText, true, 5, 10);
          } else if (pasteBackupImage != null) {
            Clipboard.SetImage(pasteBackupImage);
          } else if (pasteBackupFiles != null && pasteBackupFiles.Count > 0) {
            Clipboard.SetFileDropList(pasteBackupFiles);
          }
        } catch { } finally {
          hasClipboardBackup = false;
          pasteBackupText = null;
          if (pasteBackupImage != null) { pasteBackupImage.Dispose(); pasteBackupImage = null; }
          pasteBackupFiles = null;
          suppressClearTimer.Start();
        }
      };

      clipPollTimer.Interval = 550;
      clipPollTimer.Tick += delegate {
        if (suppressClipboard) return;
        uint seq = GetClipboardSequenceNumber();
        if (seq != lastClipboardSeq) {
          CaptureClipboard(true);
        }
      };
      clipPollTimer.Start();

      liveActivityDebounceTimer = new System.Threading.Timer(_ => FlushLiveActivityUpdate(), null, Timeout.Infinite, Timeout.Infinite);

      Controls.Add(new Label {
        Text = L("Engawa", "Engawa", "縁側 · Engawa"),
        Font = new Font(uiFontName, 16f, FontStyle.Bold),
        Location = new Point(26, 20), AutoSize = true
      });
      Controls.Add(new Label {
        Text = L("用手機打字、同步剪貼簿與互傳檔案，全部只在你的 Wi-Fi 內進行", "Type from phone, sync clipboard & share files over local Wi-Fi", "iPhoneから入力・クリップボード同期・ファイル送信をローカルWi-Fiで完結"),
        Font = new Font(uiFontName, 8.8f),
        ForeColor = Color.FromArgb(148, 152, 168),
        Location = new Point(28, 52), AutoSize = true
      });

      lblClients.SetBounds(28, 86, 356, 22);
      lblClients.Font = new Font(uiFontName, 9.5f, FontStyle.Bold);
      lblClients.ForeColor = Color.FromArgb(100, 216, 145);
      lblClients.Text = L("○ 等待手機連線…", "○ Waiting for phone...");
      Controls.Add(lblClients);

      lblFocus.SetBounds(28, 112, 356, 34);
      lblFocus.Font = new Font(uiFontName, 8.8f);
      lblFocus.ForeColor = Color.FromArgb(182, 186, 200);
      lblFocus.Text = L("目前聚焦：在電腦點擊任意輸入框即可同步", "Focused: Click any text box on Windows to sync");
      Controls.Add(lblFocus);

      Controls.Add(new Label {
        Text = L("區網連線網址（手機瀏覽器開啟即可免裝 App）", "Local URL (open in any mobile browser)"),
        Font = new Font(uiFontName, 8.5f),
        ForeColor = Color.FromArgb(144, 148, 164),
        Location = new Point(28, 158), AutoSize = true
      });

      var urlBox = new Panel { Bounds = new Rectangle(28, 180, 266, 32), BackColor = Color.FromArgb(30, 32, 40) };
      urlBox.Paint += delegate(object s, PaintEventArgs pe) {
        pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var path = CreateRoundedRect(new Rectangle(0, 0, urlBox.Width - 1, urlBox.Height - 1), 8))
        using (var pen = new Pen(Color.FromArgb(52, 55, 68), 1f)) {
          pe.Graphics.DrawPath(pen, path);
        }
      };
      txtUrl.SetBounds(10, 7, 246, 20);
      txtUrl.ReadOnly = true;
      txtUrl.BackColor = Color.FromArgb(30, 32, 40);
      txtUrl.ForeColor = Color.FromArgb(125, 195, 255);
      txtUrl.BorderStyle = BorderStyle.None;
      urlBox.Controls.Add(txtUrl);
      Controls.Add(urlBox);

      var btnCopy = MakeButton(L("複製網址", "Copy URL"), 302, 180, 82, 32, Color.FromArgb(10, 132, 255));
      btnCopy.Click += delegate {
        Clipboard.SetText(txtUrl.Text);
        Log(L("已複製連線網址至剪貼簿。", "Copied pairing URL to clipboard."));
      };
      Controls.Add(btnCopy);

      Controls.Add(new Label {
        Text = L("拖曳檔案或網址到此視窗（或點右下角圖示）即可傳給手機", "Drag files or URLs here (or click the tray icon) to send to phone"),
        Font = new Font(uiFontName, 8.2f),
        ForeColor = Color.FromArgb(126, 130, 146),
        Location = new Point(28, 222), AutoSize = true
      });

      var btnSendFile = MakeButton(L("傳送檔案", "Send File"), 28, 258, 92, 34, Color.FromArgb(10, 132, 255));
      btnSendFile.Click += delegate {
        using (var dlg = new OpenFileDialog { Title = L("選擇要傳送到手機的檔案", "Choose files to send"), Multiselect = true }) {
          if (dlg.ShowDialog() == DialogResult.OK) {
            foreach (var f in dlg.FileNames) ShareTargetToPhone(f);
          }
        }
      };
      Controls.Add(btnSendFile);

      var btnRefreshIp = MakeButton(L("刷新 IP", "Refresh IP"), 128, 258, 80, 34, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnRefreshIp.Click += delegate {
        UpdateConnectionUi();
        if (discovery != null) discovery.SendMdnsAnnouncement(120);
        Log(L("已重新偵測區網 IP：" + GetLocalIPv4(), "Refreshed local IP: " + GetLocalIPv4()));
      };
      Controls.Add(btnRefreshIp);

      var btnCheckUpdate = MakeButton(L("檢查更新", "Updates"), 216, 258, 84, 34, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnCheckUpdate.Click += delegate { CheckForUpdates(true); };
      Controls.Add(btnCheckUpdate);

      var btnAdvanced = MakeButton(L("進階 ▾", "More ▾"), 308, 258, 76, 34, Color.FromArgb(30, 32, 40), Color.FromArgb(52, 55, 68));
      btnAdvanced.Click += delegate {
        advExpanded = !advExpanded;
        advPanel.Visible = advExpanded;
        btnAdvanced.Text = advExpanded ? L("收合 ▴", "Less ▴") : L("進階 ▾", "More ▾");
        ClientSize = new Size(620, advExpanded ? 516 : 316);
      };
      Controls.Add(btnAdvanced);

      var qrPad = new Panel { Bounds = new Rectangle(414, 72, 180, 180), BackColor = Color.White };
      picQr.SetBounds(8, 8, 164, 164);
      picQr.SizeMode = PictureBoxSizeMode.Zoom;
      picQr.BackColor = Color.White;
      qrPad.Controls.Add(picQr);
      Controls.Add(qrPad);

      var lblQrHint = new Label {
        Text = L("用 iPhone 相機掃描即可配對連線", "Scan with iPhone Camera to pair", "iPhoneのカメラでスキャンして接続"),
        Bounds = new Rectangle(414, 258, 180, 18),
        TextAlign = ContentAlignment.TopCenter,
        ForeColor = Color.FromArgb(150, 154, 170),
        Font = new Font(uiFontName, 8.4f)
      };
      Controls.Add(lblQrHint);

      var lnkAppStore = new LinkLabel {
        Text = L("App Store 下載 iOS 版 ↗", "Download iOS App ↗", "App Store で iOS 版を入手 ↗"),
        Bounds = new Rectangle(414, 278, 180, 20),
        TextAlign = ContentAlignment.TopCenter,
        LinkColor = Color.FromArgb(100, 175, 255),
        ActiveLinkColor = Color.FromArgb(160, 210, 255),
        VisitedLinkColor = Color.FromArgb(100, 175, 255),
        LinkBehavior = LinkBehavior.HoverUnderline,
        Font = new Font(uiFontName, 8.4f, FontStyle.Bold)
      };
      lnkAppStore.LinkClicked += delegate {
        try {
          Process.Start(new ProcessStartInfo("https://apps.apple.com/app/remoteinput/id6843201241") { UseShellExecute = true });
        } catch { }
      };
      Controls.Add(lnkAppStore);

      advPanel = new Panel { Bounds = new Rectangle(28, 308, 566, 194), Visible = false, BackColor = Color.Transparent };
      lblApns.SetBounds(0, 0, 566, 20);
      lblApns.ForeColor = Color.FromArgb(156, 156, 172);
      advPanel.Controls.Add(lblApns);

      lblReceiveFolder.SetBounds(0, 24, 396, 24);
      lblReceiveFolder.ForeColor = Color.FromArgb(182, 186, 200);
      lblReceiveFolder.Font = new Font(uiFontName, 8.6f);
      lblReceiveFolder.AutoEllipsis = true;
      UpdateReceiveFolderLabel();
      advPanel.Controls.Add(lblReceiveFolder);

      var btnChooseFolder = MakeButton(L("接收位置", "Save Folder", "保存先変更"), 402, 22, 92, 26, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnChooseFolder.Font = new Font(uiFontName, 8.4f);
      btnChooseFolder.Click += delegate {
        using (var dlg = new FolderBrowserDialog {
          Description = L("選擇從手機接收檔案的預設資料夾", "Choose default folder for files sent from phone", "スマホから受信したファイルの保存先フォルダを選択"),
          SelectedPath = GetEffectiveReceiveFolder()
        }) {
          if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath)) {
            receiveFolder = dlg.SelectedPath;
            try { Directory.CreateDirectory(receiveFolder); } catch { }
            SaveState();
            UpdateReceiveFolderLabel();
            Log(L("已更新接收資料夾：", "Updated receive folder: ", "受信フォルダを変更しました：") + receiveFolder);
          }
        }
      };
      advPanel.Controls.Add(btnChooseFolder);

      var btnOpenFolder = MakeButton(L("開啟", "Open", "開く"), 500, 22, 66, 26, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnOpenFolder.Font = new Font(uiFontName, 8.4f);
      btnOpenFolder.Click += delegate { OpenReceiveFolder(); };
      advPanel.Controls.Add(btnOpenFolder);

      txtLog.SetBounds(0, 56, 566, 92);
      txtLog.Multiline = true;
      txtLog.ReadOnly = true;
      txtLog.ScrollBars = ScrollBars.Vertical;
      txtLog.BackColor = Color.FromArgb(16, 17, 22);
      txtLog.ForeColor = Color.FromArgb(165, 168, 182);
      txtLog.BorderStyle = BorderStyle.FixedSingle;
      advPanel.Controls.Add(txtLog);

      var btnTestPush = MakeButton(L("測試推播", "Test Push"), 0, 156, 108, 30, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnTestPush.Click += delegate { SendTestPush(); };
      advPanel.Controls.Add(btnTestPush);

      var btnReloadApns = MakeButton(L("重載 APNs", "Reload APNs"), 116, 156, 108, 30, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnReloadApns.Click += delegate { ReloadApns(true); };
      advPanel.Controls.Add(btnReloadApns);

      var btnResetToken = MakeButton(L("重設配對碼", "Reset Token"), 232, 156, 112, 30, Color.FromArgb(36, 38, 48), Color.FromArgb(56, 59, 74));
      btnResetToken.Click += delegate { ResetPairingToken(); };
      advPanel.Controls.Add(btnResetToken);
      Controls.Add(advPanel);

      Icon appIcon = null;
      try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
      if (appIcon != null) Icon = appIcon;

      tray.Text = L("Engawa", "Engawa", "縁側 (Engawa)");
      baseTrayIcon = appIcon ?? SystemIcons.Application;
      badgeTrayIcon = CreateBadgeIcon(baseTrayIcon);
      tray.Icon = baseTrayIcon;
      tray.Visible = true;
      tray.MouseClick += delegate(object s, MouseEventArgs e) {
        ClearTrayBadge();
        if (e.Button == MouseButtons.Left) {
          ToggleDropZone();
        }
      };
      tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
      var menu = new ContextMenuStrip();
      menu.Items.Add(L("顯示視窗", "Show Window"), null, delegate { Show(); WindowState = FormWindowState.Normal; Activate(); });
      menu.Items.Add(L("傳送目前網頁 (Ctrl+Alt+S)", "Send Active Webpage (Ctrl+Alt+S)"), null, delegate { ShareForegroundBrowserUrl(); });
      menu.Items.Add(L("開啟接收資料夾", "Open Receive Folder", "受信フォルダを開く"), null, delegate { OpenReceiveFolder(); });
      menu.Items.Add(L("傳送檔案到手機…", "Send File to Phone..."), null, delegate {
        using (var dlg = new OpenFileDialog { Title = L("選擇要傳送到手機的檔案", "Choose a file to send to your phone") }) {
          if (dlg.ShowDialog() == DialogResult.OK) ShareTargetToPhone(dlg.FileName);
        }
      });
      menu.Items.Add(L("測試 APNs 推播", "Send Test Push"), null, delegate { SendTestPush(); });
      menu.Items.Add(L("清空剪貼簿紀錄", "Clear Clipboard History"), null, delegate {
        lock (clipboardItems) clipboardItems.Clear();
        if (ws != null) ws.BroadcastClipboard(clipboardItems);
        Log(L("已清空 Windows 剪貼簿同步紀錄。", "Cleared synced Windows clipboard history."));
      });
      menu.Items.Add(L("結束", "Quit"), null, delegate { tray.Visible = false; Application.Exit(); });
      tray.ContextMenuStrip = menu;

      Shown += delegate {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--minimized") >= 0) Hide();
      };

      FormClosing += delegate(object s, FormClosingEventArgs e) {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
      };

      StartServer();
      discovery = new LanDiscoveryResponder(() => GetLocalIPv4(), Port, () => pairingToken);
      discovery.UdpMouseReceived += (action, dx, dy) => HandleMouseAction(action, dx, dy);
      discovery.UdpGamepadReceived += (mode, btns, lx, ly, rx, ry, lt, rt) => gamepad.ApplyState(mode, btns, lx, ly, rx, ry, lt, rt);
      discovery.Start();
      ReloadApns(false);
      uia.Start();
      media.MediaChanged += info => {
        if (ws != null) ws.BroadcastMedia(info);
        if (lastEditableFocus == null && (ws == null || ws.ClientCount == 0)) {
          QueueLiveActivityFromMediaOrIdle(info);
        }
      };
      media.DiagnosticLog = msg => SafeUI(() => Log(msg));
      media.Start();
      RefreshMediaPollingActive();
      UpdateConnectionUi();
      Log(L("伺服器已啟動於連接埠 " + Port + "（Token=" + pairingToken + "，UDP 探索埠 " + LanDiscoveryResponder.DiscoveryPort + "）",
            "Server listening on port " + Port + " (Token=" + pairingToken + ", UDP discovery " + LanDiscoveryResponder.DiscoveryPort + ")"));
      Log(gamepad.IsDriverInstalled
        ? L("虛擬手把驅動（ViGEmBus）：已安裝（支援 Xbox 360 / DualShock 4）", "Virtual Gamepad Driver (ViGEmBus): Installed (Xbox 360 / DualShock 4)")
        : L("虛擬手把驅動（ViGEmBus）：未安裝（將自動使用鍵盤映射模式）", "Virtual Gamepad Driver (ViGEmBus): Not installed (keyboard fallback active)"));
      Log(L("提示：按 Ctrl + Alt + P 可手動對已註冊 iPhone 發送喚醒推播。",
            "Tip: Press Ctrl + Alt + P to send a wake notification to your paired iPhone."));
      CheckFirewall();
      if (!string.IsNullOrEmpty(this.initialSendTarget)) {
        ShareTargetToPhone(this.initialSendTarget);
      }
    }

    sealed class PillButton : Control {
      readonly Color baseBg;
      readonly Color borderCol;
      readonly int radius;
      bool hovered;
      bool pressed;

      public PillButton(string text, int x, int y, int w, int h, Color bg, Color border, int radius = 9) {
        Text = text;
        Bounds = new Rectangle(x, y, w, h);
        baseBg = bg;
        borderCol = border;
        this.radius = radius;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Color.Transparent;
      }

      protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
      protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
      protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
      protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
      protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

      protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Color fill = baseBg;
        if (pressed) fill = ControlPaint.Dark(baseBg, 0.08f);
        else if (hovered) fill = ControlPaint.Light(baseBg, 0.08f);

        using (var path = CreateRoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), radius))
        using (var brush = new SolidBrush(fill)) {
          e.Graphics.FillPath(brush, path);
          if (borderCol != Color.Empty) {
            using (var pen = new Pen(borderCol, 1f)) e.Graphics.DrawPath(pen, path);
          }
        }
        TextRenderer.DrawText(
          e.Graphics, Text, Font, new Rectangle(0, 0, Width, Height),
          ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
        );
      }
    }

    static System.Drawing.Drawing2D.GraphicsPath CreateRoundedRect(Rectangle bounds, int radius) {
      int d = radius * 2;
      var path = new System.Drawing.Drawing2D.GraphicsPath();
      path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
      path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
      path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
      path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
      path.CloseFigure();
      return path;
    }

    static PillButton MakeButton(string text, int x, int y, int w, int h, Color bg, Color border = default(Color)) {
      return new PillButton(text, x, y, w, h, bg, border, 9);
    }

    void StartServer() {
      if (ws != null) { ws.Dispose(); ws = null; }
      string htmlPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web", "index.html");
      ws = new WsServer(Port, pairingToken, () => {
        if (File.Exists(htmlPath)) return File.ReadAllText(htmlPath, Encoding.UTF8);
        try {
          using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("RemoteInputBridge.web.index.html")) {
            if (s != null) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
          }
        } catch { }
        return "<html><body>Missing web/index.html</body></html>";
      });
      WireWsEvents();
      ws.Start();
    }

    void WireWsEvents() {
      ws.ClientCountChanged += count => {
        uia.SetHasClients(count > 0);
        RefreshMediaPollingActive();
        if (count == 0) {
          gamepad.ResetState();
          lock (liveActivityLock) {
            lastPushedLaSignature = null;
          }
        }
        if (count > 0) {
          if (lastEditableFocus != null) ws.BroadcastFocus(lastEditableFocus);
          else ws.BroadcastFocus(new FocusFieldInfo { SessionId = "", IsEditable = false, AppName = "", FieldName = "", Text = "" });
          List<string> clipSnap;
          lock (clipboardItems) clipSnap = new List<string>(clipboardItems);
          ws.BroadcastClipboard(clipSnap);
          if (!string.IsNullOrEmpty(lastClipboardImageDataUrl)) {
            ws.BroadcastClipboardImage(lastClipboardImageDataUrl, lastClipboardImageW, lastClipboardImageH, lastClipboardImageUrl);
          }
          List<PendingShareItem> toDeliver = null;
          lock (pendingSharesLock) {
            if (pendingShares.Count > 0) {
              toDeliver = new List<PendingShareItem>(pendingShares);
              pendingShares.Clear();
            }
          }
          if (toDeliver != null) {
            DateTime nowUtc = DateTime.UtcNow;
            foreach (var item in toDeliver) {
              if ((nowUtc - item.CreatedUtc).TotalMinutes >= 10) continue;
              if (item.FileEntry != null) ws.BroadcastShareFile(item.FileEntry, GetLocalIPv4(), Port);
              else if (!string.IsNullOrEmpty(item.Url)) ws.BroadcastShareUrl(item.Url, item.Title);
            }
          }
          ws.BroadcastMedia(media.GetSnapshot());
        }
        SafeUI(() => {
          lblClients.Text = L("已連線裝置數：" + count, "Connected devices: " + count);
          Log(L("連線數變更：" + count, "Connected devices changed: " + count));
        });
      };

      ws.TextReceived += (sid, text) => {
        string err;
        bool ok = uia.ApplyRemoteText(sid, text, out err);
        if (ok && lastEditableFocus != null && (string.IsNullOrEmpty(sid) || lastEditableFocus.SessionId == sid)) {
          lastEditableFocus.Text = text ?? "";
        }
        if (!ok && !string.IsNullOrEmpty(err)) SafeUI(() => Log(L("寫入失敗：" + err, "Write failed: " + err)));
      };

      ws.KeyActionReceived += key => {
        HandleKeyAction(key);
      };

      ws.MediaActionReceived += (action, pos) => {
        media.HandleAction(action, pos);
      };

      ws.GamepadStateReceived += (mode, btns, lx, ly, rx, ry, lt, rt) => {
        gamepad.ApplyState(mode, btns, lx, ly, rx, ry, lt, rt);
      };

      ws.GamepadDisconnectReceived += () => {
        gamepad.Unplug();
      };

      ws.MouseActionReceived += (action, dx, dy) => {
        HandleMouseAction(action, dx, dy);
      };

      ws.PairRequested += (reqId, deviceName) => {
        SafeUI(() => HandlePairRequest(reqId, deviceName));
      };

      ws.LocalShareRequested += target => {
        SafeUI(() => ShareTargetToPhone(target));
      };

      ws.ReceiveFolderProvider = () => GetEffectiveReceiveFolder();
      ws.UrlUploaded += url => {
        SafeUI(() => {
          Log(L("已開啟來自手機的網頁：", "Opened webpage from phone: ", "スマホから受信したWebページを開きました：") + url);
          try {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
          } catch { }
          ShowWindowsToast(
            L("已開啟來自手機的網頁", "Opened webpage from phone", "スマホのWebページを開きました"),
            url,
            null
          );
        });
      };

      ws.FileUploaded += (savedPath, size) => {
        SafeUI(() => {
          string name = Path.GetFileName(savedPath);
          string summary = name + " (" + FormatBytes(size) + ")";
          Log(L("已從手機接收檔案：", "Received file from phone: ", "スマホからファイルを受信：") + summary);
          ShowWindowsToast(
            L("已收到來自手機的檔案", "File received from phone", "スマホからファイルを受信しました"),
            summary,
            savedPath
          );
        });
      };
    }

    void QueuePendingOrSend(WsServer.SharedFileEntry fileEntry, string url, string title, string pushSummary, string shareId) {
      if (ws.ClientCount > 0) {
        if (fileEntry != null) ws.BroadcastShareFile(fileEntry, GetLocalIPv4(), Port);
        else if (!string.IsNullOrEmpty(url)) ws.BroadcastShareUrl(url, title);
        return;
      }
      lock (pendingSharesLock) {
        pendingShares.Add(new PendingShareItem {
          FileEntry = fileEntry,
          Url = url ?? "",
          Title = title ?? "",
          CreatedUtc = DateTime.UtcNow
        });
        if (pendingShares.Count > 50) pendingShares.RemoveAt(0);
      }
      if (apnsCfg.IsReady && !string.IsNullOrEmpty(apnsCfg.DeviceToken)) {
        lock (pendingSharesLock) {
          if (pendingPushBatchCount == 0) {
            pendingPushFirstLabel = pushSummary ?? "";
            pendingPushFirstId = shareId ?? "";
          }
          pendingPushBatchCount++;
          if (sharePushDebounceTimer == null) {
            sharePushDebounceTimer = new System.Threading.Timer(_ => FlushSharePush(), null, 350, Timeout.Infinite);
          } else {
            sharePushDebounceTimer.Change(350, Timeout.Infinite);
          }
        }
      }
    }

    void FlushSharePush() {
      int count;
      string firstLabel, firstId;
      lock (pendingSharesLock) {
        count = pendingPushBatchCount;
        firstLabel = pendingPushFirstLabel;
        firstId = pendingPushFirstId;
        pendingPushBatchCount = 0;
        pendingPushFirstLabel = "";
        pendingPushFirstId = "";
      }
      if (count <= 0 || !apnsCfg.IsReady || string.IsNullOrEmpty(apnsCfg.DeviceToken)) return;
      string pushTitle = L("電腦傳來新內容", "New item from PC");
      string pushBody = count > 1
        ? L(string.Format("收到 {0} 個項目（{1} 等）", count, firstLabel), string.Format("{0} items ({1}...)", count, firstLabel))
        : firstLabel;
      string outLog;
      bool ok = apns.SendShareAlert(apnsCfg, pushTitle, pushBody, firstId, out outLog);
      if (!ok) SafeUI(() => Log(L("背景傳檔推播失敗：", "Background share push failed: ") + outLog));
      if (!string.IsNullOrEmpty(apnsCfg.ActivityToken)) {
        bool isFile = !string.Equals(firstId, "url", StringComparison.OrdinalIgnoreCase);
        string laHeader = count > 1
          ? L(string.Format("收到 {0} 個傳送項目", count), string.Format("{0} Items Received", count))
          : (isFile ? L("收到電腦檔案", "File from PC") : L("收到電腦網頁", "Link from PC"));
        string laSub = count > 1
          ? L(string.Format("共 {0} 個項目 · 點一下查看", count), string.Format("{0} items · Tap to view", count))
          : L("點一下查看與儲存", "Tap to view & save");
        QueueLiveActivityState(new PendingLiveActivityState {
          Mode = "share",
          AppName = laHeader,
          FieldName = firstLabel,
          ShareTitle = firstLabel,
          ShareSubtitle = laSub,
          ShareIsFile = isFile,
          Signature = string.Format("share|{0}|{1}|{2}", count, firstLabel, firstId)
        });
      }
    }

    void ShareTargetToPhone(string target) {
      if (string.IsNullOrWhiteSpace(target) || ws == null) return;
      target = target.Trim();
      if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
          target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
        QueuePendingOrSend(null, target, target, target, "url");
        Log(L("已傳送網頁至手機：" + target, "Shared URL to phone: " + target));
        return;
      }
      if (!File.Exists(target)) return;
      if (target.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) {
        try {
          foreach (string line in File.ReadAllLines(target, Encoding.UTF8)) {
            if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) {
              string u = line.Substring(4).Trim();
              string title = Path.GetFileNameWithoutExtension(target);
              QueuePendingOrSend(null, u, title, title, "url");
              Log(L("已傳送網頁捷徑至手機：" + title, "Shared web link to phone: " + title));
              return;
            }
          }
        } catch { }
      }
      var entry = ws.RegisterSharedFile(target);
      if (entry != null) {
        QueuePendingOrSend(entry, null, null, entry.FileName, entry.Id);
        Log(L("已傳送檔案至手機：" + entry.FileName, "Shared file to phone: " + entry.FileName));
      }
    }

    void HandleKeyAction(string key) {
      if (string.IsNullOrEmpty(key)) return;
      if (key == "enter") SendSingleKey(0x0D);
      else if (key == "esc") SendSingleKey(0x1B);
      else if (key == "slide_prev") SendSingleKey(0x25);
      else if (key == "slide_next") SendSingleKey(0x27);
      else if (key == "slide_black") SendSingleKey(0x42);
      else if (key == "undo") SendKeyCombo(0x11, 0x5A);
      else if (key == "redo") SendKeyCombo(0x11, 0x59);
      else if (key == "copy") SendKeyCombo(0x11, 0x43);
      else if (key == "paste") SendKeyCombo(0x11, 0x56);
      else if (key == "cut") SendKeyCombo(0x11, 0x58);
      else if (key == "select_all") SendKeyCombo(0x11, 0x41);
      else if (key == "alt_tab") SendKeyCombo(0x12, 0x09);
      else if (key == "ctrl_tab") SendKeyCombo(0x11, 0x09);
      else if (key == "screenshot") SendKeyCombo(0x5B, 0x10, 0x53);
      else if (key == "lock") { try { LockWorkStation(); } catch { } }
    }

    static void SendSingleKey(ushort vk) {
      var inputs = new Input[2];
      inputs[0].type = 1; inputs[0].data.keyboard.key = vk;
      inputs[1].type = 1; inputs[1].data.keyboard.key = vk; inputs[1].data.keyboard.flags = 2;
      SendInput(2, inputs, Marshal.SizeOf(typeof(Input)));
    }

    static void SendKeyCombo(params ushort[] vks) {
      if (vks == null || vks.Length == 0) return;
      var inputs = new Input[vks.Length * 2];
      for (int i = 0; i < vks.Length; i++) {
        inputs[i].type = 1; inputs[i].data.keyboard.key = vks[i];
      }
      for (int i = 0; i < vks.Length; i++) {
        int idx = vks.Length + i;
        inputs[idx].type = 1; inputs[idx].data.keyboard.key = vks[vks.Length - 1 - i];
        inputs[idx].data.keyboard.flags = 2;
      }
      SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
    }

    readonly object smoothLock = new object();
    readonly AutoResetEvent smoothSignal = new AutoResetEvent(false);
    double smoothRemX, smoothRemY;
    Thread smoothThread;
    volatile bool smoothDisposed;

    void EnsureSmoothThread() {
      if (smoothThread != null || smoothDisposed) return;
      smoothThread = new Thread(MouseSmoothLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
      smoothThread.Start();
    }

    void MouseSmoothLoop() {
      while (!smoothDisposed) {
        smoothSignal.WaitOne();
        if (smoothDisposed) break;
        bool timerActive = false;
        try {
          timeBeginPeriod(1);
          timerActive = true;
          while (!smoothDisposed) {
            int stepX = 0, stepY = 0;
            bool done = false;
            lock (smoothLock) {
              double ax = Math.Abs(smoothRemX);
              double ay = Math.Abs(smoothRemY);
              if (ax < 0.5 && ay < 0.5) {
                smoothRemX = 0;
                smoothRemY = 0;
                done = true;
              } else if (ax <= 1.5 && ay <= 1.5) {
                stepX = (int)Math.Round(smoothRemX);
                stepY = (int)Math.Round(smoothRemY);
                smoothRemX = 0;
                smoothRemY = 0;
              } else {
                double sx = smoothRemX * 0.42;
                double sy = smoothRemY * 0.42;
                stepX = sx > 0 ? Math.Max(1, (int)Math.Floor(sx)) : (sx < 0 ? Math.Min(-1, (int)Math.Ceiling(sx)) : 0);
                stepY = sy > 0 ? Math.Max(1, (int)Math.Floor(sy)) : (sy < 0 ? Math.Min(-1, (int)Math.Ceiling(sy)) : 0);
                if (stepX == 0 && ax >= 0.5) stepX = smoothRemX > 0 ? 1 : -1;
                if (stepY == 0 && ay >= 0.5) stepY = smoothRemY > 0 ? 1 : -1;
                smoothRemX -= stepX;
                smoothRemY -= stepY;
              }
            }
            if (done) break;
            if (stepX != 0 || stepY != 0) SendMouseDelta(stepX, stepY);
            Thread.Sleep(4);
          }
        } catch { } finally {
          if (timerActive) { try { timeEndPeriod(1); } catch { } }
        }
      }
    }

    static void SendMouseDelta(int dx, int dy) {
      var inp = new Input[1];
      inp[0].type = 0; inp[0].data.mouse.x = dx; inp[0].data.mouse.y = dy; inp[0].data.mouse.flags = 0x0001;
      SendInput(1, inp, Marshal.SizeOf(typeof(Input)));
    }

    void FlushSmoothMouse() {
      int fx = 0, fy = 0;
      lock (smoothLock) {
        fx = (int)Math.Round(smoothRemX);
        fy = (int)Math.Round(smoothRemY);
        smoothRemX = 0;
        smoothRemY = 0;
      }
      if (fx != 0 || fy != 0) SendMouseDelta(fx, fy);
    }

    void HandleMouseAction(string action, int dx, int dy) {
      if (action == "move") {
        if (dx == 0 && dy == 0) return;
        bool sendNow = false;
        lock (smoothLock) {
          if (Math.Abs(smoothRemX) < 0.5 && Math.Abs(smoothRemY) < 0.5 && Math.Abs(dx) <= 3 && Math.Abs(dy) <= 3) {
            sendNow = true;
          } else {
            smoothRemX += dx;
            smoothRemY += dy;
          }
        }
        if (sendNow) {
          SendMouseDelta(dx, dy);
        } else {
          EnsureSmoothThread();
          smoothSignal.Set();
        }
      } else if (action == "scroll") {
        var inp = new Input[1];
        inp[0].type = 0; inp[0].data.mouse.data = unchecked((uint)dy); inp[0].data.mouse.flags = 0x0800;
        SendInput(1, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "left_click") {
        FlushSmoothMouse();
        var inp = new Input[2];
        inp[0].type = 0; inp[0].data.mouse.flags = 0x0002;
        inp[1].type = 0; inp[1].data.mouse.flags = 0x0004;
        SendInput(2, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "right_click") {
        FlushSmoothMouse();
        var inp = new Input[2];
        inp[0].type = 0; inp[0].data.mouse.flags = 0x0008;
        inp[1].type = 0; inp[1].data.mouse.flags = 0x0010;
        SendInput(2, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "left_down" || action == "left_up" || action == "right_down" || action == "right_up") {
        FlushSmoothMouse();
        var inp = new Input[1];
        inp[0].type = 0;
        inp[0].data.mouse.flags = action == "left_down" ? 0x0002u : action == "left_up" ? 0x0004u : action == "right_down" ? 0x0008u : 0x0010u;
        SendInput(1, inp, Marshal.SizeOf(typeof(Input)));
      }

      ws.ApnsTokenReceived += (devToken, actToken, sandbox) => {
        bool changed = false;
        if (!string.IsNullOrEmpty(devToken) && devToken != apnsCfg.DeviceToken) { apnsCfg.DeviceToken = devToken; changed = true; }
        if (!string.IsNullOrEmpty(actToken) && actToken != apnsCfg.ActivityToken) {
          apnsCfg.ActivityToken = actToken;
          changed = true;
          lock (liveActivityLock) {
            lastPushedLaSignature = null;
          }
          RefreshMediaPollingActive();
        }
        if (sandbox.HasValue && apnsCfg.UseSandbox != sandbox.Value) { apnsCfg.UseSandbox = sandbox.Value; changed = true; }
        if (changed) SaveState();
        SafeUI(() => {
          UpdateApnsLabel();
          Log(L("已收到並儲存 iPhone APNs Token" + (sandbox.HasValue ? ("（Sandbox=" + sandbox.Value + "）") : "") + "。",
                "Saved iPhone APNs token" + (sandbox.HasValue ? (" (Sandbox=" + sandbox.Value + ")") : "") + "."));
        });
      };
    }

    static bool TrySetClipboardUnicode(IntPtr owner, string text) {
      if (text == null) text = "";
      for (int attempt = 0; attempt < 6; attempt++) {
        if (OpenClipboard(owner)) {
          IntPtr hGlobal = IntPtr.Zero;
          try {
            EmptyClipboard();
            int bytes = (text.Length + 1) * 2;
            hGlobal = GlobalAlloc(0x0002, (UIntPtr)bytes); // GMEM_MOVEABLE
            if (hGlobal == IntPtr.Zero) return false;
            IntPtr ptr = GlobalLock(hGlobal);
            if (ptr == IntPtr.Zero) { GlobalFree(hGlobal); return false; }
            try {
              Marshal.Copy(text.ToCharArray(), 0, ptr, text.Length);
              Marshal.WriteInt16(ptr, text.Length * 2, 0);
            } finally {
              GlobalUnlock(hGlobal);
            }
            if (SetClipboardData(13, hGlobal) == IntPtr.Zero) { // CF_UNICODETEXT
              GlobalFree(hGlobal);
              return false;
            }
            hGlobal = IntPtr.Zero; // Owned by Windows clipboard now
            return true;
          } finally {
            CloseClipboard();
          }
        }
        Thread.Sleep(5);
      }
      return false;
    }

    bool uiaWired;
    void EnsureUiaWired() {
      if (uiaWired) return;
      uiaWired = true;
      uia.SafeClipboardPaste = text => {
        var done = new ManualResetEventSlim(false);
        try {
          if (IsHandleCreated) {
            BeginInvoke((Action)delegate {
              try {
                suppressClearTimer.Stop();
                restoreClipboardTimer.Stop();
                suppressClipboard = true;
                if (!hasClipboardBackup) {
                  if (Clipboard.ContainsText()) {
                    pasteBackupText = Clipboard.GetText();
                  } else if (Clipboard.ContainsImage()) {
                    try { pasteBackupImage = Clipboard.GetImage(); } catch { }
                  } else if (Clipboard.ContainsFileDropList()) {
                    try { pasteBackupFiles = Clipboard.GetFileDropList(); } catch { }
                  }
                  hasClipboardBackup = true;
                }
                if (TrySetClipboardUnicode(Handle, text)) {
                  var inputs = new Input[4];
                  inputs[0].type = 1; inputs[0].data.keyboard.key = 0x11; // Ctrl down
                  inputs[1].type = 1; inputs[1].data.keyboard.key = 0x56; // V down
                  inputs[2].type = 1; inputs[2].data.keyboard.key = 0x56; inputs[2].data.keyboard.flags = 2;
                  inputs[3].type = 1; inputs[3].data.keyboard.key = 0x11; inputs[3].data.keyboard.flags = 2;
                  SendInput(4, inputs, Marshal.SizeOf(typeof(Input)));
                } else {
                  UiaWatcher.SendUnicodeString(text);
                }
              } catch { } finally {
                suppressClearTimer.Stop();
                suppressClearTimer.Start();
                if (hasClipboardBackup) restoreClipboardTimer.Start();
                done.Set();
              }
            });
            done.Wait(1500);
          }
        } catch { }
      };

      uia.FocusChanged += info => {
        lastEditableFocus = info.IsEditable ? info : null;
        if (ws != null) ws.BroadcastFocus(info);
        SafeUI(() => {
          lblFocus.Text = info.IsEditable
            ? string.Format(L("目前聚焦：{0} · {1}（{2} 字）", "Focused: {0} · {1} ({2} chars)"), info.AppName, info.FieldName, (info.Text ?? "").Length)
            : L("目前聚焦輸入框：未選取可編輯區域", "Focused text field: None");
        });
        // When iPhone is in background/locked (ws.ClientCount == 0), push Live Activity via APNs Relay.
        // When foregrounded & connected on LAN Wi-Fi, iOS updates ActivityKit directly in <5ms with artwork.
        if ((ws == null || ws.ClientCount == 0) && apnsCfg.IsReady && !string.IsNullOrEmpty(apnsCfg.ActivityToken)) {
          if (info.IsEditable) {
            string app = string.IsNullOrEmpty(info.AppName) ? "Windows" : info.AppName;
            string field = string.IsNullOrEmpty(info.FieldName) ? L("文字輸入框", "Text Field") : info.FieldName;
            QueueLiveActivityState(new PendingLiveActivityState {
              Mode = "input",
              AppName = app,
              FieldName = field,
              Signature = "input|" + app + "|" + field
            });
          } else {
            QueueLiveActivityFromMediaOrIdle(media.GetSnapshot());
          }
        }
      };
    }

    void RefreshMediaPollingActive() {
      bool active = (ws != null && ws.ClientCount > 0) ||
        (apnsCfg != null && apnsCfg.IsReady && !string.IsNullOrEmpty(apnsCfg.ActivityToken));
      media.SetHasClients(active);
    }

    static string CleanMediaAppDisplay(string raw) {
      if (string.IsNullOrWhiteSpace(raw)) return "Media";
      string s = raw.Trim();
      if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
      string lower = s.ToLowerInvariant();
      if (lower == "spotify") return "Spotify";
      if (lower == "chrome") return "Chrome";
      if (lower == "msedge") return "Edge";
      if (lower == "firefox") return "Firefox";
      if (lower == "vlc") return "VLC";
      int bang = s.LastIndexOf('!');
      if (bang >= 0 && bang + 1 < s.Length) return s.Substring(bang + 1);
      return s;
    }

    void QueueLiveActivityFromMediaOrIdle(MediaStateInfo info) {
      if (apnsCfg == null || !apnsCfg.IsReady || string.IsNullOrEmpty(apnsCfg.ActivityToken)) return;
      if (info != null && info.HasSession && !string.IsNullOrWhiteSpace(info.Title)) {
        string app = CleanMediaAppDisplay(info.AppId);
        string title = info.Title.Trim();
        string artist = (info.Artist ?? "").Trim();
        bool hasValidDuration = info.DurationSec > 0 && info.DurationSec <= 86400;
        bool isLive = !hasValidDuration;
        string liveArt = info.LiveArtBase64 ?? "";
        QueueLiveActivityState(new PendingLiveActivityState {
          Mode = "media",
          AppName = app,
          FieldName = title,
          MediaTitle = title,
          MediaArtist = artist,
          IsPlaying = info.IsPlaying,
          IsLive = isLive,
          MediaArtBase64 = liveArt,
          PositionSec = hasValidDuration ? (double?)info.PositionSec : null,
          DurationSec = hasValidDuration ? (double?)info.DurationSec : null,
          Signature = string.Format("media|{0}|{1}|{2}|{3}|{4}|{5}", app, title, artist, info.IsPlaying, isLive, liveArt.Length)
        });
      } else {
        string idleField = L("等待電腦輸入框焦點", "Waiting for PC text field");
        QueueLiveActivityState(new PendingLiveActivityState {
          Mode = "input",
          AppName = "RemoteInputBridge",
          FieldName = idleField,
          Signature = "input|RemoteInputBridge|" + idleField
        });
      }
    }

    void QueueLiveActivityState(PendingLiveActivityState next) {
      if (next == null) return;
      lock (liveActivityLock) {
        if (string.Equals(next.Signature, lastPushedLaSignature, StringComparison.Ordinal)) {
          return;
        }
        pendingLaState = next;
      }
      if (liveActivityDebounceTimer != null) {
        liveActivityDebounceTimer.Change(250, Timeout.Infinite);
      }
    }

    void FlushLiveActivityUpdate() {
      PendingLiveActivityState state;
      lock (liveActivityLock) {
        state = pendingLaState;
        pendingLaState = null;
        if (state == null || string.Equals(state.Signature, lastPushedLaSignature, StringComparison.Ordinal)) {
          return;
        }
        lastPushedLaSignature = state.Signature;
      }
      if (!apnsCfg.IsReady || string.IsNullOrEmpty(apnsCfg.ActivityToken)) return;
      ThreadPool.QueueUserWorkItem(_ => {
        string outMsg;
        if (!apns.SendLiveActivityUpdate(
          apnsCfg,
          state.Mode,
          state.AppName,
          state.FieldName,
          state.MediaTitle,
          state.MediaArtist,
          state.IsPlaying,
          state.IsLive,
          state.MediaArtBase64,
          state.PositionSec,
          state.DurationSec,
          state.ShareTitle,
          state.ShareSubtitle,
          state.ShareIsFile,
          out outMsg
        )) {
          SafeUI(() => Log(L("Live Activity 更新失敗：" + outMsg, "Live Activity update failed: " + outMsg)));
        }
      });
    }

    void UpdateConnectionUi() {
      string lanIp = GetLocalIPv4();
      string localUrl = string.Format("http://{0}:{1}/?token={2}", lanIp, Port, pairingToken);
      // Apple Universal Link QR code: native iPhone Camera opens Engawa directly if installed,
      // or opens https://makotolab.tw/pair (client-side hash fragment only; IP & token never leave the device)
      // with App Store link + local browser fallback.
      string universalPairUrl = string.Format(
        "https://makotolab.tw/pair#host={0}&port={1}&token={2}",
        Uri.EscapeDataString(lanIp), Port, Uri.EscapeDataString(pairingToken)
      );
      txtUrl.Text = localUrl;
      var old = picQr.Image;
      picQr.Image = QrEncoder.RenderBitmap(universalPairUrl, 6, 4);
      if (old != null) old.Dispose();
      EnsureUiaWired();
    }

    void ReloadApns(bool logResult) {
      string dev = apnsCfg.DeviceToken, act = apnsCfg.ActivityToken;
      string msg;
      apnsCfg.LoadFromFile(ApnsConfig.FindConfigPath(), out msg);
      apnsCfg.DeviceToken = dev;
      apnsCfg.ActivityToken = act;
      UpdateApnsLabel();
      if (logResult || !string.IsNullOrEmpty(msg)) Log(msg);
    }

    void UpdateApnsLabel() {
      string p8State = apnsCfg.IsRelayMode
        ? L("Push Relay 已就緒", "Push Relay Ready")
        : (apnsCfg.IsReady ? L("本地 APNs 已就緒", "Local APNs Ready") : L("APNs 未設定", "APNs Not Configured"));
      string devState = !string.IsNullOrEmpty(apnsCfg.DeviceToken) ? "DeviceToken ✓" : L("無 DeviceToken", "No DeviceToken");
      string actState = !string.IsNullOrEmpty(apnsCfg.ActivityToken) ? "LiveActivity ✓" : L("無 LiveActivity", "No LiveActivity");
      lblApns.Text = string.Format("{0} · {1} · {2}", p8State, devState, actState);
    }

    void CheckForUpdates(bool userTriggered) {
      ThreadPool.QueueUserWorkItem(_ => {
        try {
          ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
          string json = null;
          string[] apiUrls = new[] {
            "https://api.github.com/repos/lancer1234/Engawa/releases/latest",
            "https://api.github.com/repos/lancer1234/RemoteInputBridge/releases/latest"
          };
          foreach (string apiUrl in apiUrls) {
            try {
              var req = (HttpWebRequest)WebRequest.Create(apiUrl);
              req.UserAgent = "Engawa/" + AppVersion;
              req.Timeout = 5000;
              using (var resp = (HttpWebResponse)req.GetResponse())
              using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                json = sr.ReadToEnd();
              }
              if (!string.IsNullOrEmpty(json)) break;
            } catch { }
          }
          if (string.IsNullOrEmpty(json)) throw new Exception("Unable to reach GitHub releases");
          {
            string tag = ReadJsonStr(json, "tag_name");
            if (string.IsNullOrEmpty(tag)) return;
            string remoteVer = tag.TrimStart('v', 'V');
            Version vRemote, vLocal;
            if (Version.TryParse(remoteVer, out vRemote) && Version.TryParse(AppVersion, out vLocal) && vRemote > vLocal) {
              string pageUrl = "https://github.com/lancer1234/Engawa/releases/tag/" + tag;
              string setupUrl = FindSetupAssetUrl(json, tag);
              SafeUI(() => {
                Log(L("發現新版本 " + tag + "：", "New version available (" + tag + "): ") + pageUrl);
                if (userTriggered) {
                  var res = MessageBox.Show(
                    L("發現新版本 " + tag + "（目前為 v" + AppVersion + "）。\n是否立即自動下載並原地更新？",
                      "New version " + tag + " is available (current: v" + AppVersion + ").\nDownload and install update now?"),
                    "RemoteInputBridge",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information
                  );
                  if (res == DialogResult.Yes) {
                    DownloadAndInstallUpdate(tag, setupUrl, pageUrl);
                  }
                }
              });
            } else if (userTriggered) {
              SafeUI(() => MessageBox.Show(
                L("目前已經是最新版本（v" + AppVersion + "）。", "You are already on the latest version (v" + AppVersion + ")."),
                "RemoteInputBridge",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
              ));
            }
          }
        } catch (Exception ex) {
          if (userTriggered) {
            SafeUI(() => Log(L("檢查更新失敗：" + ex.Message, "Update check failed: " + ex.Message)));
          }
        }
      });
    }

    static string FindSetupAssetUrl(string releaseJson, string tag) {
      if (!string.IsNullOrEmpty(releaseJson)) {
        var urls = new List<string>();
        var matches = System.Text.RegularExpressions.Regex.Matches(releaseJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
        for (int i = 0; i < matches.Count; i++) {
          string u = matches[i].Groups[1].Value.Replace("\\/", "/");
          if (u.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) urls.Add(u);
        }
        foreach (string u in urls) {
          if (u.IndexOf("Engawa", StringComparison.OrdinalIgnoreCase) >= 0 &&
              u.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0) return u;
        }
        foreach (string u in urls) {
          if (u.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase) ||
              u.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0) return u;
        }
        if (urls.Count > 0) return urls[0];
      }
      return "https://github.com/lancer1234/Engawa/releases/download/" + tag + "/RemoteInputBridge-Setup.exe";
    }

    void DownloadAndInstallUpdate(string tag, string setupUrl, string fallbackUrl) {
      Log(L("正在背景下載 " + tag + " 安裝檔…", "Downloading update " + tag + "..."));
      ThreadPool.QueueUserWorkItem(_ => {
        string tempPath = Path.Combine(Path.GetTempPath(), "RemoteInputBridge-Setup-" + tag + ".exe");
        try {
          ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
          using (var wc = new WebClient()) {
            wc.Headers.Add("User-Agent", "RemoteInputBridge/" + AppVersion);
            wc.DownloadFile(setupUrl, tempPath);
          }
          SafeUI(() => Log(L("下載完成，正在重新啟動並套用更新…", "Download complete. Restarting to apply update...")));
          Process.Start(new ProcessStartInfo(tempPath, "--silent") { UseShellExecute = true });
        } catch (Exception ex) {
          SafeUI(() => {
            Log(L("自動更新失敗：" + ex.Message, "Auto-update failed: " + ex.Message));
            try { Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true }); } catch { }
          });
        }
      });
    }

    void SendTestPush() {
      if (!apnsCfg.IsReady) { Log(L("測試失敗：APNs 尚未設定。", "Push failed: APNs is not configured.")); return; }
      if (string.IsNullOrEmpty(apnsCfg.DeviceToken)) {
        Log(L("測試失敗：尚未收到 iPhone 註冊的 DeviceToken，請先用 iPhone App 連線一次。", "Push failed: No DeviceToken yet. Connect your iPhone app once first."));
        return;
      }
      string title = lastEditableFocus != null ? lastEditableFocus.AppName : "RemoteInputBridge";
      string body = lastEditableFocus != null
        ? (L("點擊同步輸入：", "Tap to type: ") + lastEditableFocus.FieldName)
        : L("測試推播連線成功！點擊即可開啟同步編輯器。", "Test push succeeded! Tap to open the sync editor.");
      string sid = lastEditableFocus != null ? lastEditableFocus.SessionId : "";
      ThreadPool.QueueUserWorkItem(_ => {
        string outMsg;
        bool ok = apns.SendAlert(apnsCfg, title, body, sid, out outMsg);
        SafeUI(() => Log(ok
          ? L("已發送 APNs 測試推播！", "Sent APNs wake notification!")
          : L("APNs 推播失敗：" + outMsg, "APNs push failed: " + outMsg)));
      });
    }

    void ResetPairingToken() {
      pairingToken = GenerateToken();
      SaveState();
      StartServer();
      UpdateConnectionUi();
      Log(L("已重設配對碼並刷新 QR Code（Token=" + pairingToken + "）。", "Reset pairing token & refreshed QR code (Token=" + pairingToken + ")."));
    }

    void LoadState() {
      pairingToken = GenerateToken();
      try {
        if (File.Exists(StatePath)) {
          string json = File.ReadAllText(StatePath, Encoding.UTF8);
          string t = ReadJsonStr(json, "pairingToken");
          if (!string.IsNullOrEmpty(t)) pairingToken = t;
          apnsCfg.DeviceToken = ReadJsonStr(json, "deviceToken");
          apnsCfg.ActivityToken = ReadJsonStr(json, "activityToken");
          string sbx = ReadJsonStr(json, "useSandbox");
          if (sbx == "true" || sbx == "false") apnsCfg.UseSandbox = (sbx == "true");
          string rf = ReadJsonStr(json, "receiveFolder");
          if (!string.IsNullOrWhiteSpace(rf)) receiveFolder = rf;
        } else {
          SaveState();
        }
      } catch { }
    }

    string GetEffectiveReceiveFolder() {
      if (!string.IsNullOrWhiteSpace(receiveFolder)) return receiveFolder;
      string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Engawa");
      return dl;
    }

    void UpdateReceiveFolderLabel() {
      lblReceiveFolder.Text = L("接收資料夾：", "Receive folder: ", "保存先：") + GetEffectiveReceiveFolder();
    }

    void OpenReceiveFolder() {
      ClearTrayBadge();
      try {
        string dir = GetEffectiveReceiveFolder();
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
      } catch { }
    }

    void ClearTrayBadge() {
      try {
        if (baseTrayIcon != null && tray.Icon != baseTrayIcon) tray.Icon = baseTrayIcon;
      } catch { }
    }

    static Icon CreateBadgeIcon(Icon src) {
      if (src == null) return null;
      try {
        using (var bmp = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bmp)) {
          g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
          g.DrawIcon(src, new Rectangle(0, 0, 32, 32));
          using (var ring = new SolidBrush(Color.FromArgb(20, 22, 28))) g.FillEllipse(ring, 19, 1, 12, 12);
          using (var dot = new SolidBrush(Color.FromArgb(48, 209, 88))) g.FillEllipse(dot, 21, 3, 8, 8);
          return Icon.FromHandle(bmp.GetHicon());
        }
      } catch {
        return src;
      }
    }

    static void EnsureToastAumidRegistered() {
      try {
        SetCurrentProcessExplicitAppUserModelID(ToastAumid);
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + ToastAumid)) {
          if (k != null) {
            k.SetValue("DisplayName", "Engawa");
            k.SetValue("IconUri", Application.ExecutablePath);
          }
        }
      } catch { }
    }

    void ShowWindowsToast(string title, string body, string savedPath) {
      try {
        EnsureToastAumidRegistered();
        string escTitle = System.Security.SecurityElement.Escape(title ?? "Engawa");
        string escBody = System.Security.SecurityElement.Escape(body ?? "");
        string xmlStr =
          "<toast activationType=\"foreground\">" +
          "  <visual>" +
          "    <binding template=\"ToastGeneric\">" +
          "      <text>" + escTitle + "</text>" +
          "      <text>" + escBody + "</text>" +
          "    </binding>" +
          "  </visual>" +
          "</toast>";
        var doc = new Windows.Data.Xml.Dom.XmlDocument();
        doc.LoadXml(xmlStr);
        var toast = new Windows.UI.Notifications.ToastNotification(doc);
        toast.Activated += delegate {
          try {
            if (!string.IsNullOrEmpty(savedPath) && File.Exists(savedPath)) {
              Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + savedPath + "\"") { UseShellExecute = true });
            } else {
              OpenReceiveFolder();
            }
          } catch { }
        };
        Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(ToastAumid).Show(toast);
      } catch {
        try { tray.ShowBalloonTip(2600, title ?? "Engawa", body ?? "", ToolTipIcon.Info); } catch { }
      }
      try {
        if (badgeTrayIcon != null) tray.Icon = badgeTrayIcon;
        ShowFloatingReceiveBanner(title, body, savedPath);
      } catch { }
    }

    void ShowFloatingReceiveBanner(string title, string body, string savedPath) {
      if (receiveBanner == null || receiveBanner.IsDisposed) {
        receiveBanner = new ReceiveBannerForm(IsZh);
      }
      receiveBanner.ShowNotice(title, body, savedPath, () => { ClearTrayBadge(); OpenReceiveFolder(); });
    }

    sealed class ReceiveBannerForm : Form {
      [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
      readonly System.Windows.Forms.Timer hideTimer = new System.Windows.Forms.Timer();
      readonly bool isZh;
      string titleText = "";
      string bodyText = "";
      string targetPath = "";
      Action onFallbackFolder;

      protected override bool ShowWithoutActivation { get { return true; } }
      protected override CreateParams CreateParams {
        get {
          var cp = base.CreateParams;
          cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
          return cp;
        }
      }

      public ReceiveBannerForm(bool isZh) {
        this.isZh = isZh;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(328, 68);
        BackColor = Color.FromArgb(24, 26, 34);
        Cursor = Cursors.Hand;
        Font = new Font(isZh ? "Microsoft JhengHei UI" : "Segoe UI", 9f);

        Load += delegate {
          try {
            int pref = 2;
            DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
          } catch { }
        };

        hideTimer.Interval = 4500;
        hideTimer.Tick += delegate { hideTimer.Stop(); Hide(); };

        Click += delegate {
          hideTimer.Stop();
          Hide();
          try {
            if (!string.IsNullOrEmpty(targetPath) && File.Exists(targetPath)) {
              Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + targetPath + "\"") { UseShellExecute = true });
            } else if (onFallbackFolder != null) {
              onFallbackFolder();
            }
          } catch { }
        };
      }

      public void ShowNotice(string title, string body, string savedPath, Action fallbackOpen) {
        titleText = title ?? "Engawa";
        bodyText = body ?? "";
        targetPath = savedPath ?? "";
        onFallbackFolder = fallbackOpen;
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        if (!Visible) Show();
        Invalidate();
        hideTimer.Stop();
        hideTimer.Start();
      }

      protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var pen = new Pen(Color.FromArgb(58, 62, 78), 1f)) {
          g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
        using (var badge = new SolidBrush(Color.FromArgb(30, 74, 52))) {
          g.FillEllipse(badge, 14, 16, 36, 36);
        }
        using (var pen = new Pen(Color.FromArgb(88, 224, 148), 2.2f)) {
          pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
          pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
          pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
          g.DrawLines(pen, new[] { new Point(25, 35), new Point(30, 40), new Point(39, 29) });
        }
        using (var fTitle = new Font(Font.FontFamily, 9.4f, FontStyle.Bold))
        using (var fBody = new Font(Font.FontFamily, 8.5f)) {
          TextRenderer.DrawText(g, titleText, fTitle, new Rectangle(60, 13, Width - 74, 20), Color.FromArgb(240, 242, 248), TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
          TextRenderer.DrawText(g, bodyText, fBody, new Rectangle(60, 35, Width - 74, 20), Color.FromArgb(164, 170, 188), TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
      }
    }

    static string FormatBytes(long b) {
      if (b < 1024) return b + " B";
      if (b < 1024 * 1024) return (b / 1024.0).ToString("0.0") + " KB";
      if (b < 1024L * 1024 * 1024) return (b / (1024.0 * 1024.0)).ToString("0.0") + " MB";
      return (b / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
    }

    void SaveState() {
      try {
        string json = string.Format(
          "{{\n  \"pairingToken\": \"{0}\",\n  \"deviceToken\": \"{1}\",\n  \"activityToken\": \"{2}\",\n  \"useSandbox\": \"{3}\",\n  \"receiveFolder\": \"{4}\"\n}}\n",
          WsServer.EscapeJson(pairingToken),
          WsServer.EscapeJson(apnsCfg.DeviceToken),
          WsServer.EscapeJson(apnsCfg.ActivityToken),
          apnsCfg.UseSandbox ? "true" : "false",
          WsServer.EscapeJson(receiveFolder ?? "")
        );
        File.WriteAllText(StatePath, json, new UTF8Encoding(false));
      } catch { }
    }

    void CheckFirewall() {
      ThreadPool.QueueUserWorkItem(_ => {
        try {
          var psi = new ProcessStartInfo {
            FileName = "netsh.exe",
            Arguments = "advfirewall firewall show rule name=\"RemoteInputBridge\"",
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
          };
          using (var p = Process.Start(psi)) {
            string outText = p.StandardOutput.ReadToEnd();
            p.WaitForExit(3000);
            if (!outText.Contains("RemoteInputBridge")) {
              SafeUI(() => {
                Log(L("提醒：尚未偵測到防火牆規則。若手機連不上，請以系統管理員執行：", "Note: Firewall rule not detected. If phone cannot connect, run as Administrator:"));
                Log("netsh advfirewall firewall add rule name=\"RemoteInputBridge\" dir=in action=allow protocol=TCP localport=19845");
              });
            }
          }
        } catch { }
      });
    }

    protected override void OnHandleCreated(EventArgs e) {
      base.OnHandleCreated(e);
      int dark = 1;
      try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
      RegisterHotKey(Handle, PushHotkeyId, 0x4003, 0x50); // Ctrl + Alt + P
      RegisterHotKey(Handle, ShareUrlHotkeyId, 0x4003, 0x53); // Ctrl + Alt + S
      AddClipboardFormatListener(Handle);
      CaptureClipboard(false);
    }

    protected override void WndProc(ref Message m) {
      if (m.Msg == WM_CLIPBOARDUPDATE) {
        if (!suppressClipboard) {
          BeginInvoke((Action)delegate { CaptureClipboard(true); });
        }
        return;
      }
      if (m.Msg == 0x312 && m.WParam.ToInt32() == PushHotkeyId) {
        SendTestPush();
        return;
      }
      if (m.Msg == 0x312 && m.WParam.ToInt32() == ShareUrlHotkeyId) {
        ShareForegroundBrowserUrl();
        return;
      }
      base.WndProc(ref m);
    }

    void CaptureClipboard(bool broadcast) {
      if (suppressClipboard) return;
      uint seq = GetClipboardSequenceNumber();
      try {
        if (!Clipboard.ContainsText()) {
          if (Clipboard.ContainsImage()) {
            using (var img = Clipboard.GetImage()) {
              if (img != null && img.Width > 0 && img.Height > 0) {
                int maxDim = 1280;
                double scale = Math.Min(1.0, (double)maxDim / Math.Max(img.Width, img.Height));
                int nw = Math.Max(1, (int)Math.Round(img.Width * scale));
                int nh = Math.Max(1, (int)Math.Round(img.Height * scale));
                byte[] fullBytes;
                using (var msFull = new MemoryStream()) {
                  img.Save(msFull, System.Drawing.Imaging.ImageFormat.Png);
                  fullBytes = msFull.ToArray();
                }
                using (var bmp = new Bitmap(nw, nh))
                using (var g = Graphics.FromImage(bmp))
                using (var ms = new MemoryStream()) {
                  g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                  g.DrawImage(img, 0, 0, nw, nh);
                  bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                  string dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
                  lastClipboardSeq = seq;
                  pendingEmptySeq = 0;
                  if (dataUrl != lastClipboardImageDataUrl) {
                    lastClipboardImageDataUrl = dataUrl;
                    lastClipboardImageW = img.Width;
                    lastClipboardImageH = img.Height;
                    string fullUrl = "";
                    if (ws != null) {
                      string imgId = ws.RegisterClipboardImage(fullBytes, "image/png");
                      if (!string.IsNullOrEmpty(imgId)) {
                        fullUrl = string.Format(
                          "http://{0}:{1}/clipboard-image?id={2}&token={3}",
                          GetLocalIPv4(), Port, Uri.EscapeDataString(imgId), Uri.EscapeDataString(pairingToken ?? "")
                        );
                      }
                    }
                    lastClipboardImageUrl = fullUrl;
                    if (broadcast && ws != null) ws.BroadcastClipboardImage(dataUrl, img.Width, img.Height, fullUrl);
                  }
                  return;
                }
              }
            }
          }
          // Give delayed-render / two-step copy apps one poll cycle before marking non-text seq handled.
          if (pendingEmptySeq == seq) {
            lastClipboardSeq = seq;
            pendingEmptySeq = 0;
          } else {
            pendingEmptySeq = seq;
          }
          return;
        }
        pendingEmptySeq = 0;
        string text = Clipboard.GetText();
        lastClipboardSeq = seq;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536) return;
        List<string> snap;
        lock (clipboardItems) {
          if (clipboardItems.Count > 0 && clipboardItems[0] == text) return;
          clipboardItems.Remove(text);
          clipboardItems.Insert(0, text);
          if (clipboardItems.Count > MaxClipboardItems) clipboardItems.RemoveRange(MaxClipboardItems, clipboardItems.Count - MaxClipboardItems);
          snap = new List<string>(clipboardItems);
        }
        if (broadcast && ws != null) ws.BroadcastClipboard(snap);
      } catch {
        // Leave lastClipboardSeq unchanged so clipPollTimer retries cleanly without blocking WndProc.
      }
    }

    void SafeUI(Action act) {
      try { if (IsHandleCreated) BeginInvoke(act); } catch { }
    }

    void Log(string msg) {
      txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + "\r\n");
    }

    static string ReadJsonStr(string json, string key) {
      var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
      return m.Success ? m.Groups[1].Value : "";
    }

    static string GenerateToken() {
      byte[] b = new byte[4];
      using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
      return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    }

    static readonly string[] VirtualAdapterHints = new[] {
      "virtual", "hyper-v", "vethernet", "wsl", "vmware", "virtualbox", "vbox",
      "tailscale", "zerotier", "wireguard", "tap-", "tun", "hamachi", "nordlynx",
      "bluetooth", "npcap", "loopback", "docker", "parallels"
    };

    static bool IsLikelyVirtualAdapter(NetworkInterface ni) {
      string text = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
      foreach (string hint in VirtualAdapterHints) {
        if (text.Contains(hint)) return true;
      }
      return false;
    }

    static string GetLocalIPv4() {
      string bestIp = "127.0.0.1";
      int bestScore = int.MinValue;

      foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()) {
        if (ni.OperationalStatus != OperationalStatus.Up) continue;
        if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
            ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

        IPInterfaceProperties props;
        try { props = ni.GetIPProperties(); } catch { continue; }

        bool hasGateway = false;
        foreach (var gw in props.GatewayAddresses) {
          if (gw.Address != null && gw.Address.AddressFamily == AddressFamily.InterNetwork && !gw.Address.ToString().Equals("0.0.0.0")) {
            hasGateway = true;
            break;
          }
        }
        bool isVirtual = IsLikelyVirtualAdapter(ni);

        foreach (var ua in props.UnicastAddresses) {
          if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
          string ip = ua.Address.ToString();
          if (ip.StartsWith("169.254.") || ip == "127.0.0.1") continue;

          int score = 0;
          if (!isVirtual) score += 100;
          if (hasGateway) score += 60;
          if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 30;
          else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 25;
          if (ip.StartsWith("192.168.")) score += 20;
          else if (ip.StartsWith("10.")) score += 10;
          else if (ip.StartsWith("172.")) score += 5;

          if (score > bestScore) {
            bestScore = score;
            bestIp = ip;
          }
        }
      }
      return bestIp;
    }

    protected override void Dispose(bool disposing) {
      if (disposing) {
        smoothDisposed = true;
        try { smoothSignal.Set(); } catch { }
        if (IsHandleCreated) RemoveClipboardFormatListener(Handle);
        UnregisterHotKey(Handle, PushHotkeyId);
        UnregisterHotKey(Handle, ShareUrlHotkeyId);
        suppressClearTimer.Dispose();
        clipPollTimer.Dispose();
        if (liveActivityDebounceTimer != null) liveActivityDebounceTimer.Dispose();
        if (discovery != null) discovery.Dispose();
        if (dropZone != null) dropZone.Dispose();
        media.Dispose();
        gamepad.Dispose();
        tray.Dispose();
        uia.Dispose();
        if (ws != null) ws.Dispose();
      }
      base.Dispose(disposing);
    }

    void HandlePairRequest(string reqId, string deviceName) {
      string dev = string.IsNullOrWhiteSpace(deviceName) ? "iPhone" : deviceName.Trim();
      Log(L("收到裝置配對請求：", "Pairing request from: ", "ペアリング要求：") + dev);
      try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
      using (var topOwner = new Form { TopMost = true, StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = false, Width = 1, Height = 1, Opacity = 0 }) {
        topOwner.Show();
        topOwner.Activate();
        var res = MessageBox.Show(
          topOwner,
          string.Format(
            L("「{0}」請求與這台電腦配對連線。\n\n是否允許此裝置使用鍵盤輸入、剪貼簿與檔案互傳？",
              "\"{0}\" wants to pair with this PC.\n\nAllow keyboard input, clipboard sync, and file transfer?",
              "「{0}」からペアリング要求が届きました。\n\nキーボード入力・クリップボード・ファイル転送を許可しますか？"),
            dev
          ),
          L("Engawa · 配對確認", "Engawa · Pair Request", "縁側 · ペアリング確認"),
          MessageBoxButtons.YesNo,
          MessageBoxIcon.Question
        );
        bool approved = (res == DialogResult.Yes);
        if (ws != null) ws.ResolvePairRequest(reqId, approved);
        Log(approved
          ? L("已核准配對：" + dev, "Approved pairing: " + dev, "ペアリングを許可しました：" + dev)
          : L("已拒絕配對：" + dev, "Rejected pairing: " + dev, "ペアリングを拒否しました：" + dev));
      }
    }

    void ShareForegroundBrowserUrl() {
      string url, title;
      if (uia != null && uia.TryGetForegroundBrowserUrl(out url, out title) && !string.IsNullOrEmpty(url)) {
        string label = string.IsNullOrWhiteSpace(title) ? url : title;
        QueuePendingOrSend(null, url, label, label, "url");
        Log(L("已傳送目前網頁至手機：" + url, "Shared active webpage to phone: " + url));
        try {
          tray.ShowBalloonTip(1600, "RemoteInputBridge", L("已傳送網頁到手機：", "Sent webpage to phone: ") + label, ToolTipIcon.Info);
        } catch { }
      } else {
        Log(L("未偵測到前景瀏覽器網址，請先切到 Chrome / Edge 視窗再按 Ctrl+Alt+S。", "No active browser URL detected. Focus Chrome / Edge and press Ctrl+Alt+S."));
      }
    }

    static bool HasSupportedDropData(IDataObject data) {
      if (data == null) return false;
      return data.GetDataPresent(DataFormats.FileDrop) ||
             data.GetDataPresent("UniformResourceLocatorW") ||
             data.GetDataPresent("UniformResourceLocator") ||
             data.GetDataPresent(DataFormats.UnicodeText) ||
             data.GetDataPresent(DataFormats.Text) ||
             data.GetDataPresent(DataFormats.Html);
    }

    static DragDropEffects ChooseDropEffect(DragDropEffects allowed) {
      if ((allowed & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
      if ((allowed & DragDropEffects.Link) != 0) return DragDropEffects.Link;
      if ((allowed & DragDropEffects.Move) != 0) return DragDropEffects.Move;
      return DragDropEffects.None;
    }

    static string ReadDropStreamString(IDataObject data, string format, Encoding enc) {
      try {
        if (!data.GetDataPresent(format)) return null;
        var ms = data.GetData(format) as MemoryStream;
        if (ms == null) return null;
        string s = enc.GetString(ms.ToArray());
        int nul = s.IndexOf('\0');
        if (nul >= 0) s = s.Substring(0, nul);
        return s.Trim();
      } catch {
        return null;
      }
    }

    static List<string> ExtractDroppedTargets(IDataObject data) {
      var list = new List<string>();
      if (data == null) return list;
      if (data.GetDataPresent(DataFormats.FileDrop)) {
        var files = data.GetData(DataFormats.FileDrop) as string[];
        if (files != null) {
          foreach (var f in files) {
            if (!string.IsNullOrWhiteSpace(f) && File.Exists(f)) list.Add(f);
          }
        }
        if (list.Count > 0) return list;
      }
      string urlW = ReadDropStreamString(data, "UniformResourceLocatorW", Encoding.Unicode);
      if (!string.IsNullOrWhiteSpace(urlW)) { list.Add(urlW); return list; }
      string urlA = ReadDropStreamString(data, "UniformResourceLocator", Encoding.ASCII);
      if (!string.IsNullOrWhiteSpace(urlA)) { list.Add(urlA); return list; }
      if (data.GetDataPresent(DataFormats.UnicodeText)) {
        string t = (data.GetData(DataFormats.UnicodeText) as string ?? "").Trim();
        if (!string.IsNullOrEmpty(t)) { list.Add(t); return list; }
      }
      if (data.GetDataPresent(DataFormats.Text)) {
        string t = (data.GetData(DataFormats.Text) as string ?? "").Trim();
        if (!string.IsNullOrEmpty(t)) { list.Add(t); return list; }
      }
      if (data.GetDataPresent(DataFormats.Html)) {
        string html = data.GetData(DataFormats.Html) as string ?? "";
        var m = System.Text.RegularExpressions.Regex.Match(html, @"href\s*=\s*[""']([^""']+)[""']", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) { list.Add(m.Groups[1].Value.Trim()); return list; }
      }
      return list;
    }

    void ToggleDropZone() {
      if (dropZone == null || dropZone.IsDisposed) {
        dropZone = new DropZoneForm(
          IsZh,
          IsJa,
          target => ShareTargetToPhone(target),
          () => { Show(); WindowState = FormWindowState.Normal; Activate(); }
        );
      }
      if (dropZone.Visible) {
        dropZone.Hide();
      } else {
        var area = Screen.PrimaryScreen.WorkingArea;
        dropZone.Location = new Point(area.Right - dropZone.Width - 16, area.Bottom - dropZone.Height - 16);
        dropZone.Show();
        dropZone.Activate();
      }
    }

    sealed class DropZoneForm : Form {
      [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
      static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

      readonly Panel dropBox = new Panel();
      readonly bool isZh;
      readonly bool isJa;
      bool dragActive;
      bool sentOk;
      string sentLabel = "";
      Point dragStart;
      bool draggingWin;

      string DL(string zh, string en, string ja) { return isZh ? zh : (isJa ? ja : en); }

      public DropZoneForm(bool isZh, bool isJa, Action<string> onDropTarget, Action onOpenMain) {
        this.isZh = isZh;
        this.isJa = isJa;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(328, 248);
        BackColor = Color.FromArgb(20, 22, 28);
        ForeColor = Color.FromArgb(242, 244, 248);
        Font = new Font(isZh ? "Microsoft JhengHei UI" : (isJa ? "Yu Gothic UI" : "Segoe UI"), 9f);

        Load += delegate {
          try {
            int pref = 2; // DWMWCP_ROUND on Windows 11
            DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
          } catch { }
        };

        MouseDown += delegate(object s, MouseEventArgs e) {
          if (e.Button == MouseButtons.Left) { draggingWin = true; dragStart = e.Location; }
        };
        MouseMove += delegate(object s, MouseEventArgs e) {
          if (draggingWin) Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
        };
        MouseUp += delegate { draggingWin = false; };

        var lblTitle = new Label {
          Text = DL("傳送到手機", "Send to Phone", "スマホへ送信"),
          Font = new Font(Font.FontFamily, 10f, FontStyle.Bold),
          ForeColor = Color.FromArgb(236, 238, 245),
          Location = new Point(32, 14),
          AutoSize = true
        };
        Controls.Add(lblTitle);

        var btnClose = new PillButton("✕", 290, 10, 26, 26, Color.FromArgb(30, 33, 42), Color.Empty, 13);
        btnClose.ForeColor = Color.FromArgb(156, 162, 178);
        btnClose.Font = new Font(Font.FontFamily, 8.5f);
        btnClose.Click += delegate { Hide(); };
        Controls.Add(btnClose);

        var resetTimer = new System.Windows.Forms.Timer { Interval = 2600 };
        resetTimer.Tick += delegate {
          resetTimer.Stop();
          sentOk = false;
          sentLabel = "";
          dropBox.Invalidate();
        };

        dropBox.Bounds = new Rectangle(16, 48, 296, 138);
        dropBox.BackColor = Color.FromArgb(20, 22, 28);
        dropBox.AllowDrop = true;
        dropBox.Cursor = Cursors.Hand;
        dropBox.Paint += delegate(object s, PaintEventArgs pe) {
          var g = pe.Graphics;
          g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
          g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

          Color bg = dragActive ? Color.FromArgb(22, 40, 68) : (sentOk ? Color.FromArgb(20, 42, 34) : Color.FromArgb(27, 30, 39));
          Color border = dragActive ? Color.FromArgb(45, 145, 255) : (sentOk ? Color.FromArgb(52, 199, 120) : Color.FromArgb(54, 59, 76));
          using (var fillPath = CreateRoundedRect(new Rectangle(1, 1, dropBox.Width - 3, dropBox.Height - 3), 14))
          using (var brush = new SolidBrush(bg))
          using (var pen = new Pen(border, dragActive ? 1.8f : 1.2f)) {
            g.FillPath(brush, fillPath);
            if (!dragActive && !sentOk) pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
            g.DrawPath(pen, fillPath);
          }

          int cx = dropBox.Width / 2;
          int cy = 42;
          Color badgeBg = sentOk ? Color.FromArgb(34, 88, 62) : (dragActive ? Color.FromArgb(28, 76, 140) : Color.FromArgb(34, 48, 76));
          Color icoCol = sentOk ? Color.FromArgb(88, 224, 148) : Color.FromArgb(92, 168, 255);
          using (var bBrush = new SolidBrush(badgeBg)) {
            g.FillEllipse(bBrush, cx - 22, cy - 22, 44, 44);
          }
          using (var pen = new Pen(icoCol, 2.2f)) {
            pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
            pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
            pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
            if (sentOk) {
              g.DrawLines(pen, new[] { new Point(cx - 8, cy + 1), new Point(cx - 2, cy + 7), new Point(cx + 9, cy - 6) });
            } else {
              g.DrawLine(pen, cx, cy + 8, cx, cy - 8);
              g.DrawLine(pen, cx - 6, cy - 2, cx, cy - 8);
              g.DrawLine(pen, cx + 6, cy - 2, cx, cy - 8);
              g.DrawLine(pen, cx - 9, cy + 12, cx + 9, cy + 12);
            }
          }

          string mainTxt = sentOk
            ? DL("已傳送到手機", "Sent to Phone", "スマホへ送信しました")
            : (dragActive ? DL("放開即可立即傳送", "Release to send", "ドロップして送信") : DL("拖曳檔案或網址到這裡", "Drop file or URL here", "ファイルやURLをここにドロップ"));
          string subTxt = sentOk
            ? sentLabel
            : DL("支援照片、影片、文件 · 點擊亦可選檔", "Photos, videos, docs · or click to browse", "写真・動画・書類に対応 · クリックで選択");

          using (var fMain = new Font(Font.FontFamily, 9.8f, FontStyle.Bold))
          using (var fSub = new Font(Font.FontFamily, 8.2f)) {
            TextRenderer.DrawText(
              g, mainTxt, fMain, new Rectangle(12, 74, dropBox.Width - 24, 24),
              sentOk ? Color.FromArgb(120, 232, 168) : Color.FromArgb(238, 240, 248),
              TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );
            TextRenderer.DrawText(
              g, subTxt, fSub, new Rectangle(16, 100, dropBox.Width - 32, 22),
              Color.FromArgb(142, 148, 166),
              TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            );
          }
        };

        Action<string[], string> markSentItems = (files, singleText) => {
          string label;
          if (files != null && files.Length > 1) {
            label = isZh
              ? string.Format("共 {0} 個檔案（{1} 等）", files.Length, Path.GetFileName(files[0]))
              : (isJa
                ? string.Format("{0} 件のファイル（{1} ほか）", files.Length, Path.GetFileName(files[0]))
                : string.Format("{0} files ({1}...)", files.Length, Path.GetFileName(files[0])));
          } else {
            string raw = (files != null && files.Length == 1) ? files[0] : (singleText ?? "");
            label = File.Exists(raw) ? Path.GetFileName(raw) : raw;
          }
          if (label.Length > 36) label = label.Substring(0, 33) + "...";
          sentOk = true;
          sentLabel = label;
          dropBox.Invalidate();
          resetTimer.Stop();
          resetTimer.Start();
        };

        Action pickAndSend = delegate {
          using (var dlg = new OpenFileDialog { Title = DL("選擇要傳送到手機的檔案", "Choose files to send", "スマホへ送信するファイルを選択"), Multiselect = true }) {
            if (dlg.ShowDialog() == DialogResult.OK && dlg.FileNames.Length > 0) {
              foreach (var f in dlg.FileNames) onDropTarget(f);
              markSentItems(dlg.FileNames, null);
            }
          }
        };
        dropBox.Click += delegate { pickAndSend(); };

        dropBox.DragEnter += delegate(object s, DragEventArgs e) {
          if (HasSupportedDropData(e.Data)) {
            e.Effect = ChooseDropEffect(e.AllowedEffect);
            dragActive = true;
            dropBox.Invalidate();
          }
        };
        dropBox.DragLeave += delegate {
          dragActive = false;
          dropBox.Invalidate();
        };
        dropBox.DragDrop += delegate(object s, DragEventArgs e) {
          dragActive = false;
          dropBox.Invalidate();
          var targets = ExtractDroppedTargets(e.Data);
          if (targets.Count == 0) return;
          var fileItems = new List<string>();
          foreach (var t in targets) {
            onDropTarget(t);
            if (File.Exists(t)) fileItems.Add(t);
          }
          if (fileItems.Count > 0) markSentItems(fileItems.ToArray(), null);
          else markSentItems(null, targets[0]);
        };
        Controls.Add(dropBox);

        var btnBrowse = MakeButton(isZh ? "選擇檔案" : "Choose File", 16, 198, 142, 34, Color.FromArgb(10, 132, 255));
        btnBrowse.Click += delegate { pickAndSend(); };
        Controls.Add(btnBrowse);

        var btnMain = MakeButton(isZh ? "開啟主視窗" : "Open Window", 170, 198, 142, 34, Color.FromArgb(34, 37, 46), Color.FromArgb(54, 58, 72));
        btnMain.Click += delegate { Hide(); onOpenMain(); };
        Controls.Add(btnMain);
      }

      protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var dotBrush = new SolidBrush(Color.FromArgb(52, 211, 120))) {
          g.FillEllipse(dotBrush, 18, 19, 8, 8);
        }
        using (var pen = new Pen(Color.FromArgb(52, 56, 70), 1f)) {
          g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
      }
    }

    [STAThread]
    public static void Main(string[] args) {
      string sendTarget = null;
      if (args != null) {
        for (int i = 0; i < args.Length - 1; i++) {
          if (args[i] == "--send") { sendTarget = args[i + 1]; break; }
        }
      }
      bool created;
      using (var mutex = new Mutex(true, "Local\\RemoteInputBridgeWin", out created)) {
        if (!created) {
          if (!string.IsNullOrEmpty(sendTarget)) {
            try {
              string tok = "";
              if (File.Exists(StatePath)) tok = ReadJsonStr(File.ReadAllText(StatePath, Encoding.UTF8), "pairingToken");
              string u = string.Format("http://127.0.0.1:{0}/local-send?token={1}&target={2}", Port, Uri.EscapeDataString(tok), Uri.EscapeDataString(sendTarget));
              using (var wc = new WebClient()) wc.DownloadString(u);
            } catch { }
          }
          return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        EnsureToastAumidRegistered();
        Application.Run(new BridgeApp(sendTarget));
      }
    }
  }
}
