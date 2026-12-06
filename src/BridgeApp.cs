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
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    const int Port = 19845;
    const string AppVersion = "1.4.8";
    const int PushHotkeyId = 0x5249;
    const int WM_CLIPBOARDUPDATE = 0x031D;
    const int MaxClipboardItems = 20;

    static readonly bool IsZh = CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    static string L(string zh, string en) { return IsZh ? zh : en; }

    string pairingToken;
    readonly UiaWatcher uia = new UiaWatcher();
    readonly MediaController media = new MediaController();
    readonly GamepadBridge gamepad = new GamepadBridge();
    WsServer ws;
    LanDiscoveryResponder discovery;
    readonly ApnsSender apns = new ApnsSender();
    readonly ApnsConfig apnsCfg = new ApnsConfig();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Label lblClients = new Label();
    readonly Label lblFocus = new Label();
    readonly Label lblApns = new Label();
    readonly TextBox txtUrl = new TextBox();
    readonly TextBox txtLog = new TextBox();
    readonly PictureBox picQr = new PictureBox();
    readonly List<string> clipboardItems = new List<string>();
    readonly System.Windows.Forms.Timer suppressClearTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer clipPollTimer = new System.Windows.Forms.Timer();
    uint lastClipboardSeq;
    uint pendingEmptySeq;
    readonly object liveActivityLock = new object();
    System.Threading.Timer liveActivityDebounceTimer;
    string pendingLaApp = "";
    string pendingLaField = "";
    string lastPushedLaApp = null;
    string lastPushedLaField = null;
    volatile bool suppressClipboard;
    FocusFieldInfo lastEditableFocus;

    static string StatePath {
      get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bridge_state.json"); }
    }

    public BridgeApp() {
      LoadState();

      string uiFontName = IsZh ? "Microsoft JhengHei UI" : "Segoe UI";
      Text = L("RemoteInputBridge · Windows 端", "RemoteInputBridge · Windows");
      ClientSize = new Size(680, 424);
      FormBorderStyle = FormBorderStyle.FixedDialog;
      MaximizeBox = false;
      StartPosition = FormStartPosition.CenterScreen;
      BackColor = Color.FromArgb(26, 26, 30);
      ForeColor = Color.FromArgb(240, 240, 246);
      Font = new Font(uiFontName, 9.5f);

      suppressClearTimer.Interval = 180;
      suppressClearTimer.Tick += delegate {
        suppressClearTimer.Stop();
        lastClipboardSeq = GetClipboardSequenceNumber();
        suppressClipboard = false;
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
        Text = "RemoteInputBridge",
        Font = new Font(uiFontName, 15f, FontStyle.Bold),
        Location = new Point(22, 16), AutoSize = true
      });
      Controls.Add(new Label {
        Text = L("Windows UIA 焦點同步 + 區網 WebSocket + Apple APNs 推播閘道", "Windows Focus Sync + Local WebSocket + Apple APNs Push Gateway"),
        Font = new Font(uiFontName, 8.8f),
        ForeColor = Color.FromArgb(164, 164, 178),
        Location = new Point(24, 46), AutoSize = true
      });

      Controls.Add(new Label {
        Text = L("配對網址（手機瀏覽器開啟或供 iOS App 貼上）：", "Pairing URL (open in mobile browser or paste into iOS app):"),
        Location = new Point(22, 80), AutoSize = true, ForeColor = Color.FromArgb(180, 180, 195)
      });
      txtUrl.SetBounds(22, 104, 344, 24);
      txtUrl.ReadOnly = true;
      txtUrl.BackColor = Color.FromArgb(42, 42, 50);
      txtUrl.ForeColor = Color.FromArgb(120, 195, 255);
      txtUrl.BorderStyle = BorderStyle.FixedSingle;
      Controls.Add(txtUrl);

      var btnCopy = MakeButton(L("複製網址", "Copy URL"), 374, 103, 88, 26, Color.FromArgb(10, 132, 255));
      btnCopy.Click += delegate {
        Clipboard.SetText(txtUrl.Text);
        Log(L("已複製連線網址至剪貼簿。", "Copied pairing URL to clipboard."));
      };
      Controls.Add(btnCopy);

      lblClients.SetBounds(22, 140, 440, 20);
      lblClients.ForeColor = Color.FromArgb(140, 210, 160);
      lblClients.Text = L("已連線裝置數：0（等待手機連線…）", "Connected devices: 0 (waiting for phone...)");
      Controls.Add(lblClients);

      lblFocus.SetBounds(22, 164, 440, 20);
      lblFocus.ForeColor = Color.FromArgb(200, 200, 215);
      lblFocus.Text = L("目前聚焦輸入框：尚無", "Focused text field: None");
      Controls.Add(lblFocus);

      lblApns.SetBounds(22, 188, 440, 20);
      lblApns.ForeColor = Color.FromArgb(164, 164, 178);
      Controls.Add(lblApns);

      txtLog.SetBounds(22, 218, 440, 146);
      txtLog.Multiline = true;
      txtLog.ReadOnly = true;
      txtLog.ScrollBars = ScrollBars.Vertical;
      txtLog.BackColor = Color.FromArgb(18, 18, 22);
      txtLog.ForeColor = Color.FromArgb(175, 175, 188);
      txtLog.BorderStyle = BorderStyle.FixedSingle;
      Controls.Add(txtLog);

      picQr.SetBounds(486, 98, 172, 172);
      picQr.SizeMode = PictureBoxSizeMode.Zoom;
      picQr.BackColor = Color.White;
      Controls.Add(picQr);

      var lblQrHint = new Label {
        Text = L("用 iPhone App 掃描配對\n(remoteinput://pair)", "Scan with iPhone App\n(remoteinput://pair)"),
        Bounds = new Rectangle(482, 278, 180, 42),
        TextAlign = ContentAlignment.TopCenter,
        ForeColor = Color.FromArgb(170, 170, 184),
        Font = new Font(uiFontName, 8.5f)
      };
      Controls.Add(lblQrHint);

      var btnTestPush = MakeButton(L("測試推播", "Test Push"), 22, 376, 102, 32, Color.FromArgb(52, 52, 62));
      btnTestPush.Click += delegate { SendTestPush(); };
      Controls.Add(btnTestPush);

      var btnReloadApns = MakeButton(L("重載 APNs", "Reload APNs"), 132, 376, 102, 32, Color.FromArgb(52, 52, 62));
      btnReloadApns.Click += delegate { ReloadApns(true); };
      Controls.Add(btnReloadApns);

      var btnResetToken = MakeButton(L("重設配對碼", "Reset Token"), 242, 376, 106, 32, Color.FromArgb(52, 52, 62));
      btnResetToken.Click += delegate { ResetPairingToken(); };
      Controls.Add(btnResetToken);

      var btnRefreshIp = MakeButton(L("刷新 IP", "Refresh IP"), 356, 376, 106, 32, Color.FromArgb(52, 52, 62));
      btnRefreshIp.Click += delegate {
        UpdateConnectionUi();
        if (discovery != null) discovery.SendMdnsAnnouncement(120);
        Log(L("已重新偵測區網 IP：" + GetLocalIPv4(), "Refreshed local IP: " + GetLocalIPv4()));
      };
      Controls.Add(btnRefreshIp);

      var btnCheckUpdate = MakeButton(L("檢查更新", "Check Updates"), 486, 376, 172, 32, Color.FromArgb(52, 52, 62));
      btnCheckUpdate.Click += delegate { CheckForUpdates(true); };
      Controls.Add(btnCheckUpdate);

      tray.Text = "RemoteInputBridge";
      tray.Icon = SystemIcons.Application;
      tray.Visible = true;
      tray.MouseClick += delegate(object s, MouseEventArgs e) {
        if (e.Button == MouseButtons.Left) {
          if (Visible) Hide();
          else { Show(); WindowState = FormWindowState.Normal; Activate(); }
        }
      };
      tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
      var menu = new ContextMenuStrip();
      menu.Items.Add(L("顯示視窗", "Show Window"), null, delegate { Show(); WindowState = FormWindowState.Normal; Activate(); });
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
      media.MediaChanged += info => { if (ws != null) ws.BroadcastMedia(info); };
      media.DiagnosticLog = msg => SafeUI(() => Log(msg));
      media.Start();
      UpdateConnectionUi();
      Log(L("伺服器已啟動於連接埠 " + Port + "（Token=" + pairingToken + "，UDP 探索埠 " + LanDiscoveryResponder.DiscoveryPort + "）",
            "Server listening on port " + Port + " (Token=" + pairingToken + ", UDP discovery " + LanDiscoveryResponder.DiscoveryPort + ")"));
      Log(gamepad.IsDriverInstalled
        ? L("虛擬手把驅動（ViGEmBus）：已安裝（支援 Xbox 360 / DualShock 4）", "Virtual Gamepad Driver (ViGEmBus): Installed (Xbox 360 / DualShock 4)")
        : L("虛擬手把驅動（ViGEmBus）：未安裝（將自動使用鍵盤映射模式）", "Virtual Gamepad Driver (ViGEmBus): Not installed (keyboard fallback active)"));
      Log(L("提示：按 Ctrl + Alt + P 可手動對已註冊 iPhone 發送喚醒推播。",
            "Tip: Press Ctrl + Alt + P to send a wake notification to your paired iPhone."));
      CheckFirewall();
    }

    static Button MakeButton(string text, int x, int y, int w, int h, Color bg) {
      var b = new Button { Text = text, Bounds = new Rectangle(x, y, w, h), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Cursor = Cursors.Hand };
      b.FlatAppearance.BorderSize = 0;
      return b;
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
        media.SetHasClients(count > 0);
        if (count == 0) gamepad.ResetState();
        if (count > 0) {
          if (lastEditableFocus != null) ws.BroadcastFocus(lastEditableFocus);
          else ws.BroadcastFocus(new FocusFieldInfo { SessionId = "", IsEditable = false, AppName = "", FieldName = "", Text = "" });
          List<string> clipSnap;
          lock (clipboardItems) clipSnap = new List<string>(clipboardItems);
          ws.BroadcastClipboard(clipSnap);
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
        if (key == "enter") {
          var inputs = new Input[2];
          inputs[0].type = 1; inputs[0].data.keyboard.key = 0x0D;
          inputs[1].type = 1; inputs[1].data.keyboard.key = 0x0D; inputs[1].data.keyboard.flags = 2;
          SendInput(2, inputs, Marshal.SizeOf(typeof(Input)));
        }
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
    }

    void HandleMouseAction(string action, int dx, int dy) {
      if (action == "move") {
        var inp = new Input[1];
        inp[0].type = 0; inp[0].data.mouse.x = dx; inp[0].data.mouse.y = dy; inp[0].data.mouse.flags = 0x0001;
        SendInput(1, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "scroll") {
        var inp = new Input[1];
        inp[0].type = 0; inp[0].data.mouse.data = unchecked((uint)dy); inp[0].data.mouse.flags = 0x0800;
        SendInput(1, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "left_click") {
        var inp = new Input[2];
        inp[0].type = 0; inp[0].data.mouse.flags = 0x0002;
        inp[1].type = 0; inp[1].data.mouse.flags = 0x0004;
        SendInput(2, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "right_click") {
        var inp = new Input[2];
        inp[0].type = 0; inp[0].data.mouse.flags = 0x0008;
        inp[1].type = 0; inp[1].data.mouse.flags = 0x0010;
        SendInput(2, inp, Marshal.SizeOf(typeof(Input)));
      } else if (action == "left_down" || action == "left_up" || action == "right_down" || action == "right_up") {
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
            lastPushedLaApp = null;
            lastPushedLaField = null;
          }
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

    bool uiaWired;
    void EnsureUiaWired() {
      if (uiaWired) return;
      uiaWired = true;
      uia.SafeClipboardPaste = text => {
        var done = new ManualResetEventSlim(false);
        try {
          if (IsHandleCreated) {
            BeginInvoke((Action)delegate {
              string backupText = null;
              Image backupImage = null;
              StringCollection backupFiles = null;
              try {
                suppressClearTimer.Stop();
                suppressClipboard = true;
                if (Clipboard.ContainsText()) {
                  backupText = Clipboard.GetText();
                } else if (Clipboard.ContainsImage()) {
                  try { backupImage = Clipboard.GetImage(); } catch { }
                } else if (Clipboard.ContainsFileDropList()) {
                  try { backupFiles = Clipboard.GetFileDropList(); } catch { }
                }
                Clipboard.SetDataObject(text, true, 5, 15);
                var inputs = new Input[4];
                inputs[0].type = 1; inputs[0].data.keyboard.key = 0x11; // Ctrl down
                inputs[1].type = 1; inputs[1].data.keyboard.key = 0x56; // V down
                inputs[2].type = 1; inputs[2].data.keyboard.key = 0x56; inputs[2].data.keyboard.flags = 2;
                inputs[3].type = 1; inputs[3].data.keyboard.key = 0x11; inputs[3].data.keyboard.flags = 2;
                SendInput(4, inputs, Marshal.SizeOf(typeof(Input)));
                Thread.Sleep(120);
                if (backupText != null) {
                  Clipboard.SetDataObject(backupText, true, 5, 15);
                } else if (backupImage != null) {
                  Clipboard.SetImage(backupImage);
                } else if (backupFiles != null && backupFiles.Count > 0) {
                  Clipboard.SetFileDropList(backupFiles);
                }
              } catch { } finally {
                if (backupImage != null) backupImage.Dispose();
                // Keep suppressClipboard active briefly so async WM_CLIPBOARDUPDATE doesn't leak pasted text.
                suppressClearTimer.Stop();
                suppressClearTimer.Start();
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
        if (info.IsEditable && apnsCfg.IsReady && !string.IsNullOrEmpty(apnsCfg.ActivityToken)) {
          QueueLiveActivityUpdate(info.AppName, info.FieldName);
        }
      };
    }

    void QueueLiveActivityUpdate(string appName, string fieldName) {
      string nextApp = appName ?? "";
      string nextField = fieldName ?? "";
      lock (liveActivityLock) {
        // Ignore text-only polling events where the focused app/field label has not changed.
        if (string.Equals(nextApp, lastPushedLaApp, StringComparison.Ordinal) &&
            string.Equals(nextField, lastPushedLaField, StringComparison.Ordinal)) {
          return;
        }
        pendingLaApp = nextApp;
        pendingLaField = nextField;
      }
      if (liveActivityDebounceTimer != null) {
        liveActivityDebounceTimer.Change(300, Timeout.Infinite);
      }
    }

    void FlushLiveActivityUpdate() {
      string app, field;
      lock (liveActivityLock) {
        app = pendingLaApp;
        field = pendingLaField;
        if (string.Equals(app, lastPushedLaApp, StringComparison.Ordinal) &&
            string.Equals(field, lastPushedLaField, StringComparison.Ordinal)) {
          return;
        }
        lastPushedLaApp = app;
        lastPushedLaField = field;
      }
      if (!apnsCfg.IsReady || string.IsNullOrEmpty(apnsCfg.ActivityToken)) return;
      ThreadPool.QueueUserWorkItem(_ => {
        string outMsg;
        if (!apns.SendLiveActivityUpdate(apnsCfg, app, field, out outMsg)) {
          SafeUI(() => Log(L("Live Activity 更新失敗：" + outMsg, "Live Activity update failed: " + outMsg)));
        }
      });
    }

    void UpdateConnectionUi() {
      string lanIp = GetLocalIPv4();
      txtUrl.Text = string.Format("http://{0}:{1}/?token={2}", lanIp, Port, pairingToken);
      string pairUri = string.Format("remoteinput://pair?host={0}&port={1}&token={2}", lanIp, Port, pairingToken);
      var old = picQr.Image;
      picQr.Image = QrEncoder.RenderBitmap(pairUri, 6, 4);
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
          var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/lancer1234/RemoteInputBridge/releases/latest");
          req.UserAgent = "RemoteInputBridge/" + AppVersion;
          req.Timeout = 5000;
          using (var resp = (HttpWebResponse)req.GetResponse())
          using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
            string json = sr.ReadToEnd();
            string tag = ReadJsonStr(json, "tag_name");
            if (string.IsNullOrEmpty(tag)) return;
            string remoteVer = tag.TrimStart('v', 'V');
            Version vRemote, vLocal;
            if (Version.TryParse(remoteVer, out vRemote) && Version.TryParse(AppVersion, out vLocal) && vRemote > vLocal) {
              string pageUrl = "https://github.com/lancer1234/RemoteInputBridge/releases/tag/" + tag;
              string setupUrl = "https://github.com/lancer1234/RemoteInputBridge/releases/download/" + tag + "/RemoteInputBridge-Setup.exe";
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
        } else {
          SaveState();
        }
      } catch { }
    }

    void SaveState() {
      try {
        string json = string.Format(
          "{{\n  \"pairingToken\": \"{0}\",\n  \"deviceToken\": \"{1}\",\n  \"activityToken\": \"{2}\",\n  \"useSandbox\": \"{3}\"\n}}\n",
          WsServer.EscapeJson(pairingToken),
          WsServer.EscapeJson(apnsCfg.DeviceToken),
          WsServer.EscapeJson(apnsCfg.ActivityToken),
          apnsCfg.UseSandbox ? "true" : "false"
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
      base.WndProc(ref m);
    }

    void CaptureClipboard(bool broadcast) {
      if (suppressClipboard) return;
      uint seq = GetClipboardSequenceNumber();
      try {
        if (!Clipboard.ContainsText()) {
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
        if (IsHandleCreated) RemoveClipboardFormatListener(Handle);
        UnregisterHotKey(Handle, PushHotkeyId);
        suppressClearTimer.Dispose();
        clipPollTimer.Dispose();
        if (liveActivityDebounceTimer != null) liveActivityDebounceTimer.Dispose();
        if (discovery != null) discovery.Dispose();
        media.Dispose();
        gamepad.Dispose();
        tray.Dispose();
        uia.Dispose();
        if (ws != null) ws.Dispose();
      }
      base.Dispose(disposing);
    }

    [STAThread]
    public static void Main() {
      bool created;
      using (var mutex = new Mutex(true, "Local\\RemoteInputBridgeWin", out created)) {
        if (!created) return;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new BridgeApp());
      }
    }
  }
}
