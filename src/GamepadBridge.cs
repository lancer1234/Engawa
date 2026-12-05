using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RemoteInputBridge {
  public sealed class GamepadBridge : IDisposable {
    const uint GENERIC_READ = 0x80000000;
    const uint GENERIC_WRITE = 0x40000000;
    const uint FILE_SHARE_READ = 1;
    const uint FILE_SHARE_WRITE = 2;
    const uint OPEN_EXISTING = 3;
    const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    const uint DIGCF_PRESENT = 0x02;
    const uint DIGCF_DEVICEINTERFACE = 0x10;

    const uint IOCTL_VIGEM_PLUGIN_TARGET = 0x002AA004;
    const uint IOCTL_VIGEM_UNPLUG_TARGET = 0x002AA008;
    const uint IOCTL_VIGEM_CHECK_VERSION = 0x002AA00C;
    const uint IOCTL_VIGEM_WAIT_DEVICE_READY = 0x002AA010;
    const uint IOCTL_XUSB_SUBMIT_REPORT = 0x002AA808;
    const uint IOCTL_DS4_SUBMIT_REPORT = 0x002AA80C;

    static readonly Guid GUID_DEVINTERFACE_BUSENUM_VIGEM = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA {
      public int cbSize;
      public Guid InterfaceClassGuid;
      public int Flags;
      public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct VIGEM_CHECK_VERSION { public uint Size; public uint Version; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct VIGEM_PLUGIN_TARGET {
      public uint Size;
      public uint SerialNo;
      public uint TargetType; // 0 = Xbox360, 2 = DualShock4
      public ushort VendorId;
      public ushort ProductId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct VIGEM_UNPLUG_TARGET { public uint Size; public uint SerialNo; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct VIGEM_WAIT_DEVICE_READY { public uint Size; public uint SerialNo; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct XUSB_SUBMIT_REPORT {
      public uint Size;
      public uint SerialNo;
      public ushort wButtons;
      public byte bLeftTrigger;
      public byte bRightTrigger;
      public short sThumbLX;
      public short sThumbLY;
      public short sThumbRX;
      public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DS4_SUBMIT_REPORT {
      public uint Size;
      public uint SerialNo;
      public byte bThumbLX;
      public byte bThumbLY;
      public byte bThumbRX;
      public byte bThumbRY;
      public ushort wButtons;
      public byte bSpecial;
      public byte bTriggerL;
      public byte bTriggerR;
    }

    [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KeyboardInput keyboard; [FieldOffset(0)] public MouseInput mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputUnion data; }

    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize, out int RequiredSize, IntPtr DeviceInfoData);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, IntPtr lpInBuffer, int nInBufferSize, IntPtr lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);

    readonly object lockObj = new object();
    SafeFileHandle busHandle;
    bool pluggedIn;
    uint currentSerial = 1;
    string activeMode = "none"; // "xbox360", "ds4", "none"
    ushort logicalButtons;
    ushort forcedHoldMask;
    double lastLx, lastLy, lastRx, lastRy, lastLt, lastRt;
    readonly long[] btnPressTicks = new long[16];
    System.Threading.Timer releaseHoldTimer;
    [DllImport("kernel32.dll")] static extern void Sleep(uint dwMilliseconds);

    public bool IsDriverInstalled {
      get { return FindVigemDevicePath() != null; }
    }

    public string ActiveMode {
      get { lock (lockObj) return activeMode; }
    }

    public void ApplyState(string mode, ushort buttons, double lx, double ly, double rx, double ry, double lt, double rt) {
      lock (lockObj) {
        if (string.IsNullOrEmpty(mode)) mode = "xbox360";
        if (mode == "trackpad" || mode == "keyboard") {
          UnplugInternal();
          activeMode = mode;
          return;
        }
        if (!EnsurePluggedIn(mode)) {
          return;
        }
        activeMode = mode;

        long now = DateTime.UtcNow.Ticks;
        long minHoldTicks = TimeSpan.FromMilliseconds(55).Ticks;
        ushort prev = logicalButtons;
        ushort newForced = 0;
        long maxWaitMs = 0;
        for (int i = 0; i < 16; i++) {
          ushort bit = (ushort)(1 << i);
          bool wasDown = (prev & bit) != 0;
          bool isDown = (buttons & bit) != 0;
          if (!wasDown && isDown) {
            btnPressTicks[i] = now;
          } else if (wasDown && !isDown) {
            long elapsed = now - btnPressTicks[i];
            if (elapsed >= 0 && elapsed < minHoldTicks) {
              newForced |= bit;
              long remMs = (minHoldTicks - elapsed) / TimeSpan.TicksPerMillisecond + 2;
              if (remMs > maxWaitMs) maxWaitMs = remMs;
            }
          }
        }
        logicalButtons = buttons;
        forcedHoldMask = (ushort)((forcedHoldMask & ~buttons) | newForced);
        lastLx = lx; lastLy = ly; lastRx = rx; lastRy = ry; lastLt = lt; lastRt = rt;

        if (maxWaitMs > 0) {
          if (releaseHoldTimer == null) {
            releaseHoldTimer = new System.Threading.Timer(_ => FlushHeldButtons(), null, (int)maxWaitMs, System.Threading.Timeout.Infinite);
          } else {
            releaseHoldTimer.Change((int)maxWaitMs, System.Threading.Timeout.Infinite);
          }
        }

        ushort effective = (ushort)(logicalButtons | forcedHoldMask);
        if (mode == "ds4") {
          SubmitDs4(effective, lx, ly, rx, ry, lt, rt);
        } else {
          SubmitXusb(effective, lx, ly, rx, ry, lt, rt);
        }
      }
    }

    void FlushHeldButtons() {
      lock (lockObj) {
        if (forcedHoldMask == 0 || !pluggedIn) return;
        forcedHoldMask = 0;
        if (activeMode == "ds4") {
          SubmitDs4(logicalButtons, lastLx, lastLy, lastRx, lastRy, lastLt, lastRt);
        } else if (activeMode == "xbox360") {
          SubmitXusb(logicalButtons, lastLx, lastLy, lastRx, lastRy, lastLt, lastRt);
        }
      }
    }

    public void ResetState() {
      lock (lockObj) {
        logicalButtons = 0;
        forcedHoldMask = 0;
        if (pluggedIn) {
          if (activeMode == "ds4") SubmitDs4(0, 0, 0, 0, 0, 0, 0);
          else SubmitXusb(0, 0, 0, 0, 0, 0, 0);
        }
      }
    }

    public void Unplug() {
      lock (lockObj) {
        UnplugInternal();
        activeMode = "none";
      }
    }

    bool EnsurePluggedIn(string mode) {
      uint targetType = mode == "ds4" ? 2u : 0u;
      uint serial = mode == "ds4" ? 2u : 1u;
      if (pluggedIn && activeMode == mode && busHandle != null && !busHandle.IsInvalid) return true;
      if (pluggedIn) {
        UnplugInternal();
        System.Threading.Thread.Sleep(150);
      }

      string path = FindVigemDevicePath();
      if (path == null) return false;

      busHandle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
      if (busHandle == null || busHandle.IsInvalid) return false;

      var ver = new VIGEM_CHECK_VERSION { Size = (uint)Marshal.SizeOf(typeof(VIGEM_CHECK_VERSION)), Version = 0x0001 };
      if (!SendIoctl(busHandle, IOCTL_VIGEM_CHECK_VERSION, ver)) {
        busHandle.Dispose();
        busHandle = null;
        return false;
      }

      currentSerial = serial;
      var plug = new VIGEM_PLUGIN_TARGET {
        Size = (uint)Marshal.SizeOf(typeof(VIGEM_PLUGIN_TARGET)),
        SerialNo = currentSerial,
        TargetType = targetType,
        VendorId = 0,
        ProductId = 0
      };
      if (!SendIoctl(busHandle, IOCTL_VIGEM_PLUGIN_TARGET, plug)) {
        busHandle.Dispose();
        busHandle = null;
        return false;
      }

      pluggedIn = true;
      // Give Windows PnP a moment to finish starting the HID child PDO
      System.Threading.Thread.Sleep(120);
      return true;
    }

    void UnplugInternal() {
      if (busHandle != null && !busHandle.IsInvalid) {
        if (pluggedIn) {
          var unplug = new VIGEM_UNPLUG_TARGET { Size = (uint)Marshal.SizeOf(typeof(VIGEM_UNPLUG_TARGET)), SerialNo = currentSerial };
          SendIoctl(busHandle, IOCTL_VIGEM_UNPLUG_TARGET, unplug);
        }
        busHandle.Dispose();
      }
      busHandle = null;
      pluggedIn = false;
    }

    void SubmitXusb(ushort buttons, double lx, double ly, double rx, double ry, double lt, double rt) {
      if (!pluggedIn || busHandle == null || busHandle.IsInvalid) return;
      var rep = new XUSB_SUBMIT_REPORT {
        Size = (uint)Marshal.SizeOf(typeof(XUSB_SUBMIT_REPORT)),
        SerialNo = currentSerial,
        wButtons = buttons,
        bLeftTrigger = ToByte01(lt),
        bRightTrigger = ToByte01(rt),
        sThumbLX = ToShortAxis(lx),
        sThumbLY = ToShortAxis(ly),
        sThumbRX = ToShortAxis(rx),
        sThumbRY = ToShortAxis(ry)
      };
      if (!SendReportWithBusyRetry(IOCTL_XUSB_SUBMIT_REPORT, rep)) UnplugInternal();
    }

    void SubmitDs4(ushort buttons, double lx, double ly, double rx, double ry, double lt, double rt) {
      if (!pluggedIn || busHandle == null || busHandle.IsInvalid) return;
      ushort ds4Btns = MapToDs4Buttons(buttons);
      byte special = (byte)((buttons & 0x0400) != 0 ? 0x01 : 0x00); // PS button
      var rep = new DS4_SUBMIT_REPORT {
        Size = (uint)Marshal.SizeOf(typeof(DS4_SUBMIT_REPORT)),
        SerialNo = currentSerial,
        bThumbLX = ToByteAxis(lx),
        bThumbLY = ToByteAxis(-ly), // DS4 Y axis is inverted (0=up, 255=down)
        bThumbRX = ToByteAxis(rx),
        bThumbRY = ToByteAxis(-ry),
        wButtons = ds4Btns,
        bSpecial = special,
        bTriggerL = ToByte01(lt),
        bTriggerR = ToByte01(rt)
      };
      if (!SendReportWithBusyRetry(IOCTL_DS4_SUBMIT_REPORT, rep)) UnplugInternal();
    }

    bool SendReportWithBusyRetry<T>(uint ioctl, T data) where T : struct {
      for (int i = 0; i < 12; i++) {
        if (SendIoctl(busHandle, ioctl, data)) return true;
        int err = Marshal.GetLastWin32Error();
        if (err != 170) return false; // 170 = ERROR_BUSY while PnP finishes enumerating
        System.Threading.Thread.Sleep(50);
      }
      return false;
    }

    static ushort MapToDs4Buttons(ushort b) {
      // Lower 4 bits of DS4 wButtons are D-pad hat (0=N, 1=NE, 2=E, 3=SE, 4=S, 5=SW, 6=W, 7=NW, 8=None)
      bool up = (b & 0x0001) != 0, down = (b & 0x0002) != 0, left = (b & 0x0004) != 0, right = (b & 0x0008) != 0;
      ushort hat = 8;
      if (up && right) hat = 1;
      else if (down && right) hat = 3;
      else if (down && left) hat = 5;
      else if (up && left) hat = 7;
      else if (up) hat = 0;
      else if (right) hat = 2;
      else if (down) hat = 4;
      else if (left) hat = 6;

      ushort outB = hat;
      if ((b & 0x4000) != 0) outB |= 0x0010; // Square (X)
      if ((b & 0x1000) != 0) outB |= 0x0020; // Cross (A)
      if ((b & 0x2000) != 0) outB |= 0x0040; // Circle (B)
      if ((b & 0x8000) != 0) outB |= 0x0080; // Triangle (Y)
      if ((b & 0x0100) != 0) outB |= 0x0100; // L1
      if ((b & 0x0200) != 0) outB |= 0x0200; // R1
      if ((b & 0x0020) != 0) outB |= 0x1000; // Share
      if ((b & 0x0010) != 0) outB |= 0x2000; // Options
      if ((b & 0x0040) != 0) outB |= 0x4000; // L3
      if ((b & 0x0080) != 0) outB |= 0x8000; // R3
      return outB;
    }

    static short ToShortAxis(double v) {
      double clamped = Math.Max(-1.0, Math.Min(1.0, v));
      return (short)Math.Round(clamped * 32767.0);
    }

    static byte ToByteAxis(double v) {
      double clamped = Math.Max(-1.0, Math.Min(1.0, v));
      return (byte)Math.Round((clamped + 1.0) * 127.5);
    }

    static byte ToByte01(double v) {
      double clamped = Math.Max(0.0, Math.Min(1.0, v));
      return (byte)Math.Round(clamped * 255.0);
    }

    static bool SendIoctl<T>(SafeFileHandle h, uint ioctl, T data) where T : struct {
      int size = Marshal.SizeOf(typeof(T));
      IntPtr ptr = Marshal.AllocHGlobal(size);
      try {
        Marshal.StructureToPtr(data, ptr, false);
        int returned;
        return DeviceIoControl(h, ioctl, ptr, size, IntPtr.Zero, 0, out returned, IntPtr.Zero);
      } finally {
        Marshal.FreeHGlobal(ptr);
      }
    }

    static string FindVigemDevicePath() {
      Guid guid = GUID_DEVINTERFACE_BUSENUM_VIGEM;
      IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
      if (set == IntPtr.Zero || set == new IntPtr(-1)) return null;
      try {
        var ifData = new SP_DEVICE_INTERFACE_DATA();
        ifData.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
        if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, 0, ref ifData)) return null;

        int required;
        SetupDiGetDeviceInterfaceDetail(set, ref ifData, IntPtr.Zero, 0, out required, IntPtr.Zero);
        if (required <= 4) return null;

        IntPtr detail = Marshal.AllocHGlobal(required);
        try {
          Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
          if (!SetupDiGetDeviceInterfaceDetail(set, ref ifData, detail, required, out required, IntPtr.Zero)) return null;
          return Marshal.PtrToStringAuto(new IntPtr(detail.ToInt64() + 4));
        } finally {
          Marshal.FreeHGlobal(detail);
        }
      } finally {
        SetupDiDestroyDeviceInfoList(set);
      }
    }

    public void Dispose() {
      if (releaseHoldTimer != null) releaseHoldTimer.Dispose();
      Unplug();
    }
  }
}
