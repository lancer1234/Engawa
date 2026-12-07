using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Engawa Setup")]
[assembly: AssemblyVersion("1.5.0.0")]

public sealed class BridgeSetup : Form {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

  static readonly bool IsZh = CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
  static readonly bool IsJa = CultureInfo.CurrentUICulture.Name.StartsWith("ja", StringComparison.OrdinalIgnoreCase);
  static readonly System.Collections.Generic.Dictionary<string, string> JaMap = new System.Collections.Generic.Dictionary<string, string> {
    { "Type or dictate on your phone and sync straight to Windows text fields and clipboard.", "iPhoneのキーボードや音声入力で、Windowsの入力欄やクリップボードへ低遅延同期します。" },
    { "Start automatically when signing in to Windows (minimized to tray)", "Windows起動時に自動開始（タスクトレイに最小化）" },
    { "Allow Windows Firewall (TCP 19845 + UDP 19846 LAN discovery)", "Windowsファイアウォールを自動許可（TCP 19845 + UDP 19846 自動検出）" },
    { "Virtual Gamepad Driver (ViGEmBus already installed ✓)", "仮想ゲームパッドドライバ（ViGEmBus インストール済み ✓）" },
    { "Install Virtual Gamepad Driver (ViGEmBus · Xbox 360 / PS4)", "仮想ゲームパッドドライバをインストール（ViGEmBus · Xbox 360 / PS4）" },
    { "Install path: ", "インストール先：" },
    { "Cancel", "キャンセル" },
    { "Install & Run", "インストールして起動" },
    { "Installing and configuring environment...", "インストールと環境設定を行っています…" },
    { "Install failed: ", "インストール失敗：" },
    { "Embedded app binary resource not found.", "内蔵アプリバイナリが見つかりませんでした。" },
    { "Are you sure you want to uninstall RemoteInputBridge?", "縁側 (Engawa / RemoteInputBridge) をアンインストールしますか？" },
    { "RemoteInputBridge has been uninstalled.", "縁側 (Engawa / RemoteInputBridge) をアンインストールしました。" }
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

  readonly CheckBox chkStartup = new CheckBox();
  readonly CheckBox chkFirewall = new CheckBox();
  readonly CheckBox chkVigem = new CheckBox();
  readonly Label lblStatus = new Label();
  readonly Button btnInstall = new Button();
  readonly Button btnCancel = new Button();
  bool busy;

  static string InstallDir {
    get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RemoteInputBridge"); }
  }
  static string ExePath { get { return Path.Combine(InstallDir, "RemoteInputBridge.exe"); } }
  static string SetupCopyPath { get { return Path.Combine(InstallDir, "Uninstall.exe"); } }
  static string ShortcutPath {
    get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "RemoteInputBridge.lnk"); }
  }
  static string SendToShortcutPath {
    get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), L("傳送到手機 (RemoteInputBridge).lnk", "Send to Phone (RemoteInputBridge).lnk")); }
  }
  const string ShellMenuRegPath = @"Software\Classes\*\shell\RemoteInputBridgeSend";
  const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
  const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RemoteInputBridge";

  public BridgeSetup() {
    string uiFontName = IsZh ? "Microsoft JhengHei UI" : (IsJa ? "Yu Gothic UI" : "Segoe UI");
    Text = L("Engawa · 安裝精靈", "Engawa · Setup", "縁側 (Engawa) · セットアップ");
    ClientSize = new Size(480, 362);
    StartPosition = FormStartPosition.CenterScreen;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    MaximizeBox = false;
    BackColor = Color.FromArgb(26, 26, 30);
    ForeColor = Color.FromArgb(240, 240, 246);
    Font = new Font(uiFontName, 9.5f);

    Controls.Add(new Label {
      Text = L("Engawa", "Engawa", "縁側 · Engawa"),
      Font = new Font(uiFontName, 18f, FontStyle.Bold),
      Location = new Point(26, 22), AutoSize = true
    });
    Controls.Add(new Label {
      Text = L("用手機打字或語音聽寫，低延遲即時同步到 Windows 輸入框與剪貼簿。", "Type or dictate on your phone and sync straight to Windows text fields and clipboard."),
      ForeColor = Color.FromArgb(172, 172, 186),
      Location = new Point(28, 60), Size = new Size(424, 36)
    });

    chkStartup.Text = L("登入 Windows 時自動啟動（縮到右下角工具列）", "Start automatically when signing in to Windows (minimized to tray)");
    chkStartup.Checked = true;
    chkStartup.SetBounds(28, 114, 424, 24);
    Controls.Add(chkStartup);

    chkFirewall.Text = L("自動放行 Windows 防火牆（TCP 19845 + UDP 19846 探索）", "Allow Windows Firewall (TCP 19845 + UDP 19846 LAN discovery)");
    chkFirewall.Checked = true;
    chkFirewall.SetBounds(28, 146, 424, 24);
    Controls.Add(chkFirewall);

    bool vigemInstalled = IsVigemInstalled();
    chkVigem.Text = vigemInstalled
      ? L("虛擬遊戲手把驅動（ViGEmBus 已安裝 ✓）", "Virtual Gamepad Driver (ViGEmBus already installed ✓)")
      : L("安裝虛擬遊戲手把驅動（ViGEmBus · Xbox 360 / PS4 支援）", "Install Virtual Gamepad Driver (ViGEmBus · Xbox 360 / PS4)");
    chkVigem.Checked = true;
    chkVigem.Enabled = !vigemInstalled;
    chkVigem.SetBounds(28, 178, 424, 24);
    Controls.Add(chkVigem);

    Controls.Add(new Label {
      Text = L("安裝路徑：", "Install path: ") + InstallDir,
      ForeColor = Color.FromArgb(138, 138, 152),
      Font = new Font(uiFontName, 8.5f),
      Location = new Point(28, 218), Size = new Size(424, 34)
    });

    lblStatus.SetBounds(28, 260, 424, 24);
    lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
    lblStatus.Text = L("準備安裝 v1.5.0（支援 Windows 10 / 11 x64）", "Ready to install v1.5.0 (Windows 10 / 11 x64)", "v1.5.0 をインストールする準備ができました (Windows 10 / 11 x64)");
    Controls.Add(lblStatus);

    btnCancel.Text = L("取消", "Cancel");
    btnCancel.SetBounds(254, 306, 92, 34);
    btnCancel.FlatStyle = FlatStyle.Flat;
    btnCancel.BackColor = Color.FromArgb(52, 52, 60);
    btnCancel.ForeColor = Color.White;
    btnCancel.FlatAppearance.BorderSize = 0;
    btnCancel.Click += delegate { Close(); };
    Controls.Add(btnCancel);

    btnInstall.Text = L("安裝並啟動", "Install & Run");
    btnInstall.SetBounds(356, 306, 102, 34);
    btnInstall.FlatStyle = FlatStyle.Flat;
    btnInstall.BackColor = Color.FromArgb(10, 132, 255);
    btnInstall.ForeColor = Color.White;
    btnInstall.FlatAppearance.BorderSize = 0;
    btnInstall.Click += OnInstallClick;
    Controls.Add(btnInstall);

    FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    int dark = 1;
    try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
  }

  async void OnInstallClick(object sender, EventArgs e) {
    if (busy) return;
    busy = true;
    btnInstall.Enabled = false; btnCancel.Enabled = false;
    chkStartup.Enabled = false; chkFirewall.Enabled = false; chkVigem.Enabled = false;
    lblStatus.ForeColor = Color.FromArgb(130, 185, 255);
    lblStatus.Text = L("正在安裝程式與設定環境…", "Installing and configuring environment...");

    try {
      bool doStartup = chkStartup.Checked;
      bool doFirewall = chkFirewall.Checked;
      bool doVigem = chkVigem.Checked && !IsVigemInstalled();
      await Task.Run(() => PerformInstall(doStartup, doFirewall, doVigem));
      lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
      lblStatus.Text = L("安裝完成！已為您啟動 Engawa。", "Installed! Engawa is now running.", "インストール完了！縁側 (Engawa) を起動しました。");
      await Task.Delay(350);
      busy = false;
      Close();
    } catch (Exception ex) {
      lblStatus.ForeColor = Color.Orange;
      lblStatus.Text = L("安裝失敗：", "Install failed: ") + ex.Message;
      btnInstall.Enabled = true; btnCancel.Enabled = true;
      chkStartup.Enabled = true; chkFirewall.Enabled = true;
      chkVigem.Enabled = !IsVigemInstalled();
    } finally {
      busy = false;
    }
  }

  static bool IsVigemInstalled() {
    try {
      using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ViGEmBus")) {
        return k != null;
      }
    } catch { return false; }
  }

  static void PerformInstall(bool startup, bool firewall, bool installVigem) {
    foreach (var p in Process.GetProcessesByName("RemoteInputBridge")) {
      try { p.Kill(); p.WaitForExit(2000); } catch { }
    }

    Directory.CreateDirectory(InstallDir);
    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("RemoteInputBridge.exe")) {
      if (s == null) throw new Exception(L("找不到內嵌主程式資源。", "Embedded app binary resource not found."));
      using (var fs = File.Create(ExePath)) s.CopyTo(fs);
    }

    string self = Assembly.GetExecutingAssembly().Location;
    if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(SetupCopyPath), StringComparison.OrdinalIgnoreCase)) {
      File.Copy(self, SetupCopyPath, true);
    }

    CreateShortcut(ShortcutPath, ExePath, InstallDir);
    try { if (File.Exists(SendToShortcutPath)) File.Delete(SendToShortcutPath); } catch { }
    RegisterContextMenu();

    using (var rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true)) {
      if (rk != null) {
        if (startup) rk.SetValue("RemoteInputBridge", "\"" + ExePath + "\" --minimized");
        else rk.DeleteValue("RemoteInputBridge", false);
      }
    }

    using (var uk = Registry.CurrentUser.CreateSubKey(UninstallRegPath)) {
      if (uk != null) {
        uk.SetValue("DisplayName", "Engawa (RemoteInputBridge) — MAKOTO LAB");
        uk.SetValue("DisplayVersion", "1.5.0");
        uk.SetValue("Publisher", "MAKOTO LAB");
        uk.SetValue("InstallLocation", InstallDir);
        uk.SetValue("URLInfoAbout", "https://github.com/lancer1234/RemoteInputBridge");
        uk.SetValue("UninstallString", "\"" + SetupCopyPath + "\" --uninstall");
        uk.SetValue("NoModify", 1, RegistryValueKind.DWord);
        uk.SetValue("NoRepair", 1, RegistryValueKind.DWord);
      }
    }

    string vigemTemp = null;
    try {
      var cmds = new System.Collections.Generic.List<string>();
      if (firewall) {
        cmds.Add("netsh advfirewall firewall delete rule name=\"RemoteInputBridge\" >nul 2>&1");
        cmds.Add("netsh advfirewall firewall delete rule name=\"RemoteInputBridge-Discovery\" >nul 2>&1");
        cmds.Add("netsh advfirewall firewall add rule name=\"RemoteInputBridge\" dir=in action=allow protocol=TCP localport=19845");
        cmds.Add("netsh advfirewall firewall add rule name=\"RemoteInputBridge-Discovery\" dir=in action=allow protocol=UDP localport=19846");
      }
      if (installVigem) {
        using (var vs = Assembly.GetExecutingAssembly().GetManifestResourceStream("ViGEmBus.exe")) {
          if (vs != null) {
            vigemTemp = Path.Combine(Path.GetTempPath(), "ViGEmBus_1.22.0_x64_x86_arm64.exe");
            using (var vfs = File.Create(vigemTemp)) vs.CopyTo(vfs);
            cmds.Add("\"" + vigemTemp + "\" /exenoui /qn /norestart");
          }
        }
      }
      if (cmds.Count > 0) {
        var psi = new ProcessStartInfo {
          FileName = "cmd.exe",
          Arguments = "/c " + string.Join(" & ", cmds.ToArray()),
          Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
        };
        var fp = Process.Start(psi);
        if (fp != null) fp.WaitForExit(60000);
      }
    } catch {
      // User may cancel UAC; do not fail installation
    } finally {
      if (vigemTemp != null) { try { File.Delete(vigemTemp); } catch { } }
    }

    Process.Start(new ProcessStartInfo(ExePath) { WorkingDirectory = InstallDir });
  }

  static void RegisterContextMenu() {
    try {
      using (var k = Registry.CurrentUser.CreateSubKey(ShellMenuRegPath)) {
        if (k != null) {
          k.SetValue("", L("Engawa：傳送至手機", "Engawa: Send to Phone", "縁側 (Engawa)：スマホへ送信"));
          k.SetValue("Icon", "\"" + ExePath + "\",0");
        }
      }
      using (var cmd = Registry.CurrentUser.CreateSubKey(ShellMenuRegPath + @"\command")) {
        if (cmd != null) {
          cmd.SetValue("", "\"" + ExePath + "\" --send \"%1\"");
        }
      }
    } catch { }
  }

  static void CreateShortcut(string lnkPath, string target, string workDir) {
    try {
      Type shellType = Type.GetTypeFromProgID("WScript.Shell");
      if (shellType == null) return;
      dynamic shell = Activator.CreateInstance(shellType);
      dynamic shortcut = shell.CreateShortcut(lnkPath);
      shortcut.TargetPath = target;
      shortcut.WorkingDirectory = workDir;
      shortcut.Description = "RemoteInputBridge";
      shortcut.Save();
    } catch { }
  }

  static void PerformUninstall() {
    var r = MessageBox.Show(
      L("確定要解除安裝 RemoteInputBridge 嗎？", "Are you sure you want to uninstall RemoteInputBridge?"),
      "RemoteInputBridge",
      MessageBoxButtons.YesNo,
      MessageBoxIcon.Question
    );
    if (r != DialogResult.Yes) return;

    foreach (var p in Process.GetProcessesByName("RemoteInputBridge")) {
      try { p.Kill(); p.WaitForExit(2000); } catch { }
    }
    try {
      using (var rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true)) {
        if (rk != null) rk.DeleteValue("RemoteInputBridge", false);
      }
    } catch { }
    try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
    try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); } catch { }
    try { if (File.Exists(SendToShortcutPath)) File.Delete(SendToShortcutPath); } catch { }
    try { Registry.CurrentUser.DeleteSubKeyTree(ShellMenuRegPath, false); } catch { }

    try {
      Process.Start(new ProcessStartInfo {
        FileName = "cmd.exe",
        Arguments = "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + InstallDir + "\"",
        WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true
      });
    } catch { }
    MessageBox.Show(
      L("已完成解除安裝 RemoteInputBridge。", "RemoteInputBridge has been uninstalled."),
      "RemoteInputBridge",
      MessageBoxButtons.OK,
      MessageBoxIcon.Information
    );
  }

  [STAThread]
  public static void Main(string[] args) {
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    if (Array.IndexOf(args, "--uninstall") >= 0) {
      PerformUninstall();
      return;
    }
    if (Array.IndexOf(args, "--silent") >= 0) {
      bool hasStartup = false;
      try {
        using (var rk = Registry.CurrentUser.OpenSubKey(RunRegPath, false)) {
          hasStartup = rk != null && rk.GetValue("RemoteInputBridge") != null;
        }
      } catch { }
      PerformInstall(hasStartup, false, false);
      return;
    }
    Application.Run(new BridgeSetup());
  }
}
