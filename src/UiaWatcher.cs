using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace RemoteInputBridge {
  public sealed class FocusFieldInfo {
    public string SessionId;
    public bool IsEditable;
    public string AppName;
    public string FieldName;
    public string Text;
    public int ProcessId;
    public IntPtr WindowHandle;
  }

  public sealed class UiaWatcher : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KeyboardInput keyboard; [FieldOffset(0)] public MouseInput mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputUnion data; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);

    readonly int selfPid = Process.GetCurrentProcess().Id;
    readonly AutomationFocusChangedEventHandler handler;
    readonly object syncLock = new object();
    readonly object applySignalLock = new object();
    AutomationElement currentElement;
    string currentSessionId = "";
    string lastSentText = "";
    bool currentIsChromium;
    bool currentHasWritableValue;
    bool currentHasTextPattern;
    string currentAppName = "";
    string currentFieldName = "";
    int currentPid;
    IntPtr currentHwnd;
    bool cursorKnownAtEnd;
    string pendingSessionId;
    string pendingText;
    bool hasPendingUpdate;
    bool workerRunning;
    long lastRemoteApplyTicks;
    string lastPollCandidate;
    int pollCandidateCount;
    string lastFocusedRuntimeKey = "";
    System.Threading.Timer debounceTimer;
    System.Threading.Timer pollTimer;
    volatile bool hasClients;
    int pollSkipCounter;
    bool disposed;

    public event Action<FocusFieldInfo> FocusChanged;
    public Action<string> SafeClipboardPaste;

    public UiaWatcher() {
      handler = OnAutomationFocusChanged;
    }

    public void SetHasClients(bool active) {
      hasClients = active;
      if (active && !disposed) {
        if (debounceTimer == null) {
          debounceTimer = new System.Threading.Timer(_ => InspectFocused(), null, 60, Timeout.Infinite);
        } else {
          debounceTimer.Change(60, Timeout.Infinite);
        }
      }
    }

    public void Start() {
      Automation.AddAutomationFocusChangedEventHandler(handler);
      pollTimer = new System.Threading.Timer(_ => PollCurrentElementText(), null, 500, 350);
    }

    void OnAutomationFocusChanged(object sender, AutomationFocusChangedEventArgs e) {
      if (disposed || !hasClients) return;
      if (debounceTimer == null) {
        debounceTimer = new System.Threading.Timer(_ => InspectFocused(), null, 40, Timeout.Infinite);
      } else {
        debounceTimer.Change(40, Timeout.Infinite);
      }
    }

    void InspectFocused() {
      if (disposed) return;
      try {
        var el = AutomationElement.FocusedElement;
        if (el == null) return;
        int pid = el.Current.ProcessId;
        if (pid == selfPid) return;
        if (el.Current.IsPassword) {
          EmitIdle();
          return;
        }

        ControlType ct;
        string frameworkId, className;
        bool isEditType, hasWritableValue, hasTextPattern, isValueReadOnly;
        object vpObj, tpObj;

        bool isWritableInput = TryEvaluateEditable(
          el, out ct, out isEditType, out hasWritableValue, out hasTextPattern, out isValueReadOnly,
          out vpObj, out tpObj, out frameworkId, out className
        );
        if (isValueReadOnly) {
          EmitIdle();
          return;
        }
        string procName = "";
        try { procName = Process.GetProcessById(pid).ProcessName ?? ""; } catch { }
        bool isWebView2 = procName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) ||
                          procName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);

        if (!isWritableInput && !isWebView2 && (frameworkId.Equals("Chrome", StringComparison.OrdinalIgnoreCase) || className.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0)) {
          // Walk up up to 4 ancestors for nested contenteditable web editors (e.g. YouTube comments).
          AutomationElement walk = el;
          for (int depth = 0; depth < 4; depth++) {
            try { walk = TreeWalker.ControlViewWalker.GetParent(walk); } catch { walk = null; }
            if (walk == null) break;
            try { if (walk.Current.ProcessId != pid) break; } catch { break; }
            string wClass = "";
            string wAuto = "";
            try { wClass = walk.Current.ClassName ?? ""; } catch { }
            try { wAuto = walk.Current.AutomationId ?? ""; } catch { }
            if (wClass == "Chrome_RenderWidgetHostHWND" || wAuto == "RootWebArea") break;

            ControlType wCt;
            string wFw, wCn;
            bool wEdit, wVal, wTxt, wRo;
            object wVp, wTp;
            if (TryEvaluateEditable(walk, out wCt, out wEdit, out wVal, out wTxt, out wRo, out wVp, out wTp, out wFw, out wCn)) {
              el = walk;
              ct = wCt;
              isEditType = wEdit;
              hasWritableValue = wVal;
              hasTextPattern = wTxt;
              vpObj = wVp;
              tpObj = wTp;
              frameworkId = wFw;
              className = wCn;
              isWritableInput = true;
              break;
            }
          }
        }
        if (!isWritableInput) {
          if (ShouldPreserveFocusOnSuggestionHover(el, ct, pid)) {
            lock (syncLock) {
              lastFocusedRuntimeKey = GetRuntimeKey(el);
            }
            return;
          }
          EmitIdle();
          return;
        }

        string text = "";
        bool readFromTextPattern = false;
        if (hasWritableValue) {
          text = ((ValuePattern)vpObj).Current.Value ?? "";
        } else if (hasTextPattern && !isWebView2) {
          readFromTextPattern = true;
          try { text = ((TextPattern)tpObj).DocumentRange.GetText(16384) ?? ""; } catch { }
        }
        text = NormalizeReadText(text, readFromTextPattern);

        string appName = string.IsNullOrEmpty(procName) ? "Unknown" : procName;
        string fieldName = el.Current.Name ?? "";
        if (string.IsNullOrWhiteSpace(fieldName)) fieldName = isEditType ? "文字輸入框" : "編輯區";

        bool recentRemote = (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastRemoteApplyTicks)) < TimeSpan.FromMilliseconds(4000).Ticks;
        bool sameSpaField = false;
        string sessionId = Guid.NewGuid().ToString("N").Substring(0, 8);
        IntPtr hwnd = new IntPtr(el.Current.NativeWindowHandle);
        bool isChromium = frameworkId.Equals("Chrome", StringComparison.OrdinalIgnoreCase) ||
                          frameworkId.Equals("Electron", StringComparison.OrdinalIgnoreCase) ||
                          className.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0;

        lock (syncLock) {
          if (recentRemote &&
              !string.IsNullOrEmpty(currentSessionId) &&
              pid == currentPid &&
              string.Equals(fieldName, currentFieldName, StringComparison.Ordinal)) {
            sameSpaField = true;
            sessionId = currentSessionId;
          }
          currentElement = el;
          currentSessionId = sessionId;
          if (!sameSpaField) {
            lastSentText = text;
            cursorKnownAtEnd = string.IsNullOrEmpty(text);
          }
          lastPollCandidate = null;
          pollCandidateCount = 0;
          lastFocusedRuntimeKey = GetRuntimeKey(el);
          currentIsChromium = isChromium;
          currentHasWritableValue = hasWritableValue;
          currentHasTextPattern = hasTextPattern;
          currentAppName = appName;
          currentFieldName = fieldName;
          currentPid = pid;
          currentHwnd = hwnd;
        }
        if (sameSpaField) return;

        var info = new FocusFieldInfo {
          SessionId = sessionId,
          IsEditable = true,
          AppName = appName,
          FieldName = fieldName,
          Text = text,
          ProcessId = pid,
          WindowHandle = hwnd
        };
        if (FocusChanged != null) FocusChanged(info);
      } catch {
        // Ignore transient COM / UIA race errors during rapid window switching
      }
    }

    static bool TryEvaluateEditable(
      AutomationElement el,
      out ControlType ct,
      out bool isEditType,
      out bool hasWritableValue,
      out bool hasTextPattern,
      out bool isValueReadOnly,
      out object vpObj,
      out object tpObj,
      out string frameworkId,
      out string className
    ) {
      ct = el.Current.ControlType;
      frameworkId = "";
      try { frameworkId = el.Current.FrameworkId ?? ""; } catch { }
      className = "";
      try { className = el.Current.ClassName ?? ""; } catch { }
      string autoId = "";
      try { autoId = el.Current.AutomationId ?? ""; } catch { }

      vpObj = null;
      bool hasValuePattern = el.TryGetCurrentPattern(ValuePattern.Pattern, out vpObj);
      isValueReadOnly = hasValuePattern && ((ValuePattern)vpObj).Current.IsReadOnly;
      hasWritableValue = hasValuePattern && !isValueReadOnly;
      tpObj = null;
      hasTextPattern = el.TryGetCurrentPattern(TextPattern.Pattern, out tpObj);
      isEditType = false;
      if (isValueReadOnly) return false;

      bool isTopWebContainer = className == "Chrome_RenderWidgetHostHWND" || autoId == "RootWebArea";
      if (ct == ControlType.Edit) {
        isEditType = true;
        return true;
      }
      if (ct == ControlType.Document || ((ct == ControlType.Custom || ct == ControlType.Group) && hasTextPattern)) {
        if (hasWritableValue) {
          isEditType = true;
          return true;
        }
        if (hasTextPattern) {
          try {
            object roAttr = ((TextPattern)tpObj).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
            if (roAttr is bool) {
              if (!((bool)roAttr)) {
                isEditType = true;
                return true;
              }
            } else if (roAttr == AutomationElement.NotSupported && el.Current.IsKeyboardFocusable && !isTopWebContainer) {
              isEditType = true;
              return true;
            }
          } catch { }
        }
      }
      return (ct == ControlType.ComboBox || ct == ControlType.Custom) && hasWritableValue;
    }

    bool ShouldPreserveFocusOnSuggestionHover(AutomationElement el, ControlType ct, int pid) {
      AutomationElement activeEl;
      string activeSid;
      int activePid;
      lock (syncLock) {
        activeEl = currentElement;
        activeSid = currentSessionId;
        activePid = currentPid;
      }
      if (activeEl == null || string.IsNullOrEmpty(activeSid) || pid != activePid) return false;
      bool isPopupOrHoverControl =
        ct == ControlType.ListItem ||
        ct == ControlType.MenuItem ||
        ct == ControlType.TreeItem ||
        ct == ControlType.DataItem ||
        ct == ControlType.List ||
        ct == ControlType.Menu ||
        ct == ControlType.ToolTip;
      if (!isPopupOrHoverControl) {
        try { isPopupOrHoverControl = !el.Current.IsKeyboardFocusable; } catch { }
      }
      if (!isPopupOrHoverControl) return false;
      try {
        return activeEl.Current.IsEnabled && !activeEl.Current.IsOffscreen;
      } catch {
        return false;
      }
    }

    void EmitIdle() {
      lock (syncLock) {
        currentElement = null;
        currentSessionId = "";
      }
      if (FocusChanged != null) {
        FocusChanged(new FocusFieldInfo { SessionId = "", IsEditable = false, AppName = "", FieldName = "", Text = "" });
      }
    }

    static bool EndsWithBopomofo(string s) {
      if (string.IsNullOrEmpty(s)) return false;
      char c = s[s.Length - 1];
      return (c >= '\u3105' && c <= '\u312F') || c == '\u02C7' || c == '\u02CA' || c == '\u02CB' || c == '\u02D9';
    }

    void PollCurrentElementText() {
      if (disposed || !hasClients) return;
      lock (applySignalLock) {
        if (workerRunning || hasPendingUpdate) return;
      }

      AutomationElement el;
      string sid, prev, appName, fieldName;
      bool hasVal, hasTxt;
      int pid;
      IntPtr hwnd;
      lock (syncLock) {
        el = currentElement;
        sid = currentSessionId;
        prev = lastSentText ?? "";
        hasVal = currentHasWritableValue;
        hasTxt = currentHasTextPattern;
        appName = currentAppName;
        fieldName = currentFieldName;
        pid = currentPid;
        hwnd = currentHwnd;
      }
      if (el == null || string.IsNullOrEmpty(sid)) return;

      bool isWebView2 = appName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) ||
                        appName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
      if (isWebView2 && (Interlocked.Increment(ref pollSkipCounter) & 1) != 0) return;

      long sinceApplyTicks = DateTime.UtcNow.Ticks - Interlocked.Read(ref lastRemoteApplyTicks);
      int cooldownMs = EndsWithBopomofo(prev) ? 3500 : 1500;
      if (sinceApplyTicks < TimeSpan.FromMilliseconds(cooldownMs).Ticks) return;

      try {
        string text = null;
        bool readFromTextPattern = false;
        if (hasVal) {
          object vpObj = null;
          if (el.TryGetCurrentPattern(ValuePattern.Pattern, out vpObj)) {
            text = ((ValuePattern)vpObj).Current.Value ?? "";
          }
        } else if (hasTxt) {
          readFromTextPattern = true;
          object tpObj = null;
          if (el.TryGetCurrentPattern(TextPattern.Pattern, out tpObj)) {
            text = ((TextPattern)tpObj).DocumentRange.GetText(16384) ?? "";
          }
        }
        if (text == null) return;
        text = NormalizeReadText(text, readFromTextPattern);
        if (string.Equals(text, prev, StringComparison.Ordinal)) {
          lastPollCandidate = null;
          pollCandidateCount = 0;
          return;
        }

        // Avoid snapping back to empty or dropping trailing newline right after a remote phone edit.
        if (prev.EndsWith("\n", StringComparison.Ordinal) &&
            string.Equals(text, prev.TrimEnd('\n'), StringComparison.Ordinal) &&
            (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastRemoteApplyTicks)) < TimeSpan.FromSeconds(3).Ticks) {
          return;
        }

        lock (applySignalLock) {
          if (workerRunning || hasPendingUpdate) return;
        }
        // Require 2 consecutive matching reads for TextPattern or right after remote apply;
        // native ValuePattern during PC typing syncs immediately on first read (~350ms).
        bool fastValueSync = hasVal && !readFromTextPattern && sinceApplyTicks > TimeSpan.FromMilliseconds(2200).Ticks;
        if (!fastValueSync && !string.Equals(text, lastPollCandidate, StringComparison.Ordinal)) {
          lastPollCandidate = text;
          pollCandidateCount = 1;
          return;
        }
        if (pollCandidateCount < 2) {
          pollCandidateCount++;
        }
        lastPollCandidate = null;
        pollCandidateCount = 0;

        lock (syncLock) {
          if (currentElement != el || currentSessionId != sid) return;
          lastSentText = text;
          cursorKnownAtEnd = false;
        }

        if (FocusChanged != null) {
          FocusChanged(new FocusFieldInfo {
            SessionId = sid,
            IsEditable = true,
            AppName = appName,
            FieldName = fieldName,
            Text = text,
            ProcessId = pid,
            WindowHandle = hwnd
          });
        }
      } catch (ElementNotAvailableException) {
        lock (syncLock) {
          if (currentElement == el) {
            currentElement = null;
            currentSessionId = "";
          } else {
            return;
          }
        }
        if (FocusChanged != null) {
          FocusChanged(new FocusFieldInfo { SessionId = "", IsEditable = false, AppName = "", FieldName = "", Text = "" });
        }
      } catch {
      }
    }

    public bool ApplyRemoteText(string sessionId, string newText, out string error) {
      error = null;
      lock (syncLock) {
        if (currentElement == null || (!string.IsNullOrEmpty(sessionId) && sessionId != currentSessionId)) {
          error = "輸入框焦點已切換";
          return false;
        }
      }

      if (newText == null) newText = "";
      newText = newText.Replace("\r\n", "\n");

      bool startWorker = false;
      lock (applySignalLock) {
        pendingSessionId = sessionId;
        pendingText = newText;
        hasPendingUpdate = true;
        if (!workerRunning) {
          workerRunning = true;
          startWorker = true;
        }
      }
      if (startWorker) {
        ThreadPool.QueueUserWorkItem(_ => ProcessPendingUpdates());
      }
      return true;
    }

    void ProcessPendingUpdates() {
      while (!disposed) {
        string sid;
        string targetText;
        lock (applySignalLock) {
          if (!hasPendingUpdate) {
            workerRunning = false;
            return;
          }
          sid = pendingSessionId;
          targetText = pendingText;
          hasPendingUpdate = false;
        }
        string err;
        ApplySingleUpdate(sid, targetText, out err);
      }
    }

    bool ApplySingleUpdate(string sessionId, string newText, out string error) {
      error = null;
      AutomationElement el;
      string prevText;
      bool isChromium;
      bool atEnd;
      lock (syncLock) {
        if (currentElement == null || (!string.IsNullOrEmpty(sessionId) && sessionId != currentSessionId)) {
          error = "輸入框焦點已切換";
          return false;
        }
        el = currentElement;
        prevText = lastSentText ?? "";
        isChromium = currentIsChromium;
        atEnd = cursorKnownAtEnd;
      }

      if (newText == prevText) return true;

      Interlocked.Exchange(ref lastRemoteApplyTicks, DateTime.UtcNow.Ticks);
      try {
        // For native Win32/WPF inputs (non-Chromium), try ValuePattern.SetValue first and verify.
        object vpObj = null;
        if (!isChromium && el.TryGetCurrentPattern(ValuePattern.Pattern, out vpObj)) {
          var vp = (ValuePattern)vpObj;
          if (!vp.Current.IsReadOnly) {
            vp.SetValue(newText);
            lock (syncLock) {
              if (currentElement == el) {
                lastSentText = newText;
                cursorKnownAtEnd = true;
              }
            }
            return true;
          }
        }

        // For Chromium / Electron / WebView2 / React editors, use real SendInput so frontend state updates!
        IntPtr fg = GetForegroundWindow();
        IntPtr hwnd = currentHwnd;
        IntPtr rootHwnd = hwnd != IntPtr.Zero ? GetAncestor(hwnd, 2) : IntPtr.Zero;
        if (rootHwnd == IntPtr.Zero) rootHwnd = hwnd;
        bool alreadyFg = fg != IntPtr.Zero && (fg == hwnd || fg == rootHwnd);
        if (!alreadyFg && rootHwnd != IntPtr.Zero) {
          SetForegroundWindow(rootHwnd);
          try { el.SetFocus(); } catch { }
        }

        if (atEnd) {
          int prefixLen = CommonPrefixLength(prevText, newText);
          int backspaces = CountTextElements(prevText, prefixLen);
          string append = newText.Substring(prefixLen);
          // In Chromium/Omnibox (inline autocomplete eats Backspace) or short inputs,
          // use atomic Ctrl+A + paste whenever any deletion/replacement is needed so punctuation is never eaten.
          bool useIncrementalBackspace = backspaces == 0 || (!isChromium && backspaces <= 16) || (newText.Length > 120 && backspaces <= 16);
          if (useIncrementalBackspace) {
            if (backspaces > 0) {
              SendVirtualKeyRepeats(0x08, backspaces);
              if (append.Length > 0) Thread.Sleep(35);
            }
            if (append.Length > 0) PasteOrTypeText(append);
          } else {
            SendCtrlA();
            Thread.Sleep(40);
            if (newText.Length > 0) PasteOrTypeText(newText);
            else SendVirtualKeyRepeats(0x08, 1);
          }
        } else {
          SendCtrlA();
          Thread.Sleep(40);
          if (newText.Length > 0) PasteOrTypeText(newText);
          else SendVirtualKeyRepeats(0x08, 1);
        }
        lock (syncLock) {
          if (currentElement == el) {
            lastSentText = newText;
            cursorKnownAtEnd = true;
          }
        }
        Interlocked.Exchange(ref lastRemoteApplyTicks, DateTime.UtcNow.Ticks);
        return true;
      } catch (Exception ex) {
        error = ex.Message;
        return false;
      }
    }

    static string GetRuntimeKey(AutomationElement el) {
      if (el == null) return "";
      try {
        int[] rid = el.GetRuntimeId();
        if (rid == null || rid.Length == 0) return "";
        return string.Join(".", Array.ConvertAll(rid, x => x.ToString()));
      } catch {
        return "";
      }
    }

    static string NormalizeReadText(string raw, bool fromTextPattern) {
      if (string.IsNullOrEmpty(raw)) return "";
      string s = raw.Replace("\r\n", "\n");
      if (fromTextPattern) {
        // UIA TextPattern.DocumentRange.GetText() commonly appends a single synthetic trailing CR or LF.
        if (s.EndsWith("\r", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
        else if (s.EndsWith("\n", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
      }
      s = s.Replace('\r', '\n');
      // Empty Chromium/Lexical/ProseMirror editors often expose "\n" or "\n\n" for an empty paragraph (<p><br></p>).
      if (s.Trim('\n').Length == 0) return "";
      return s;
    }

    static int CommonPrefixLength(string a, string b) {
      int len = Math.Min(a.Length, b.Length);
      int i = 0;
      while (i < len && a[i] == b[i]) i++;
      if (i > 0 && i < len && char.IsHighSurrogate(a[i - 1])) i--;
      return i;
    }

    static int CountTextElements(string s, int startIndex) {
      int count = 0;
      for (int i = startIndex; i < s.Length; i++) {
        if (!char.IsLowSurrogate(s[i])) count++;
      }
      return count;
    }

    void PasteOrTypeText(string text) {
      if (string.IsNullOrEmpty(text)) return;
      if (SafeClipboardPaste != null) {
        SafeClipboardPaste(text);
      } else {
        SendUnicodeString(text);
      }
    }

    static void SendCtrlA() {
      var inputs = new Input[4];
      inputs[0].type = 1; inputs[0].data.keyboard.key = 0x11; // Ctrl down
      inputs[1].type = 1; inputs[1].data.keyboard.key = 0x41; // A down
      inputs[2].type = 1; inputs[2].data.keyboard.key = 0x41; inputs[2].data.keyboard.flags = 2;
      inputs[3].type = 1; inputs[3].data.keyboard.key = 0x11; inputs[3].data.keyboard.flags = 2;
      SendInput(4, inputs, Marshal.SizeOf(typeof(Input)));
    }

    static void SendVirtualKeyRepeats(ushort vk, int count) {
      if (count <= 0) return;
      var inputs = new Input[count * 2];
      for (int i = 0; i < count; i++) {
        inputs[i * 2].type = 1; inputs[i * 2].data.keyboard.key = vk;
        inputs[i * 2 + 1].type = 1; inputs[i * 2 + 1].data.keyboard.key = vk; inputs[i * 2 + 1].data.keyboard.flags = 2;
      }
      SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
    }

    public static void SendUnicodeString(string text) {
      if (string.IsNullOrEmpty(text)) return;
      var inputs = new List<Input>(text.Length * 2);
      for (int i = 0; i < text.Length; i++) {
        ushort ch = text[i];
        if (ch == '\r') continue;
        if (ch == '\n') {
          var down = new Input { type = 1 }; down.data.keyboard.key = 0x0D;
          var up = new Input { type = 1 }; up.data.keyboard.key = 0x0D; up.data.keyboard.flags = 2;
          inputs.Add(down); inputs.Add(up);
        } else {
          var down = new Input { type = 1 }; down.data.keyboard.scan = ch; down.data.keyboard.flags = 0x0004;
          var up = new Input { type = 1 }; up.data.keyboard.scan = ch; up.data.keyboard.flags = 0x0004 | 0x0002;
          inputs.Add(down); inputs.Add(up);
        }
      }
      if (inputs.Count > 0) {
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input)));
      }
    }

    public bool TryGetForegroundBrowserUrl(out string url, out string title) {
      url = "";
      title = "";
      try {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        var root = AutomationElement.FromHandle(fg);
        if (root == null) return false;
        try { title = root.Current.Name ?? ""; } catch { }

        var edits = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        if (edits == null) return false;
        for (int i = 0; i < edits.Count; i++) {
          var ed = edits[i];
          string val = "";
          try {
            object vpObj;
            if (ed.TryGetCurrentPattern(ValuePattern.Pattern, out vpObj)) {
              val = (((ValuePattern)vpObj).Current.Value ?? "").Trim();
            }
          } catch { }
          if (string.IsNullOrEmpty(val) || val.IndexOf(' ') >= 0) continue;
          if (val.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
              val.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
            url = val;
            return true;
          }
          // Chrome/Edge often omit "https://" in the address bar ValuePattern
          string name = "";
          try { name = ed.Current.Name ?? ""; } catch { }
          bool looksLikeAddressBar =
            name.IndexOf("網址", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Address", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("搜尋", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Search", StringComparison.OrdinalIgnoreCase) >= 0;
          if (looksLikeAddressBar && val.Contains(".")) {
            url = "https://" + val;
            return true;
          }
        }
      } catch { }
      return false;
    }

    public void Dispose() {
      disposed = true;
      if (debounceTimer != null) debounceTimer.Dispose();
      if (pollTimer != null) pollTimer.Dispose();
      try { Automation.RemoveAutomationFocusChangedEventHandler(handler); } catch { }
    }
  }
}
