using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace RemoteInputBridge {
  public sealed class MediaStateInfo {
    public bool HasSession;
    public string AppId = "";
    public string Title = "";
    public string Artist = "";
    public string Album = "";
    public bool IsPlaying;
    public double PositionSec;
    public double DurationSec;
    public string ThumbBase64 = "";
    public string LiveArtBase64 = "";
  }

  public sealed class MediaController : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort key, scan; public uint flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int x, y; public uint data, flags, time; public UIntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public KeyboardInput keyboard; [FieldOffset(0)] public MouseInput mouse; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public InputUnion data; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);

    GlobalSystemMediaTransportControlsSessionManager manager;
    System.Threading.Timer pollTimer;
    volatile bool disposed;
    volatile bool hasClients;
    string lastSignature = "";
    string lastThumbKey = "";
    string lastThumbBase64 = "";
    string lastLiveArtBase64 = "";
    MediaStateInfo lastState = new MediaStateInfo();
    readonly object stateLock = new object();
    readonly object seekLock = new object();
    bool hasPendingSeek;
    double pendingSeekSec;
    bool seekWorkerRunning;
    long lastSeekTicks;

    public event Action<MediaStateInfo> MediaChanged;
    public Action<string> DiagnosticLog;

    public void SetHasClients(bool active) {
      hasClients = active;
      if (active) {
        ThreadPool.QueueUserWorkItem(_ => PollOnce(true));
      }
    }

    public MediaStateInfo GetSnapshot() {
      lock (stateLock) {
        return new MediaStateInfo {
          HasSession = lastState.HasSession,
          AppId = lastState.AppId,
          Title = lastState.Title,
          Artist = lastState.Artist,
          Album = lastState.Album,
          IsPlaying = lastState.IsPlaying,
          PositionSec = lastState.PositionSec,
          DurationSec = lastState.DurationSec,
          ThumbBase64 = lastState.ThumbBase64,
          LiveArtBase64 = lastState.LiveArtBase64
        };
      }
    }

    public void Start() {
      ThreadPool.QueueUserWorkItem(_ => {
        try {
          manager = AwaitOp(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 3000);
        } catch { }
        if (!disposed) {
          pollTimer = new System.Threading.Timer(__ => PollOnce(false), null, 500, 900);
        }
      });
    }

    void PollOnce(bool forceEmit) {
      if (disposed || manager == null) return;
      if (!forceEmit && !hasClients) return;
      try {
        var session = manager.GetCurrentSession();
        var info = new MediaStateInfo();
        if (session != null) {
          info.HasSession = true;
          info.AppId = session.SourceAppUserModelId ?? "";
          try {
            var props = AwaitOp(session.TryGetMediaPropertiesAsync(), 1000);
            if (props != null) {
              info.Title = props.Title ?? "";
              info.Artist = props.Artist ?? "";
              info.Album = props.AlbumTitle ?? "";
              string thumbKey = info.AppId + "|" + info.Title + "|" + info.Artist;
              if (thumbKey != lastThumbKey) {
                lastThumbKey = thumbKey;
                string liveArt;
                lastThumbBase64 = ReadThumbnailDataUrl(props.Thumbnail, out liveArt);
                lastLiveArtBase64 = liveArt;
              }
              info.ThumbBase64 = lastThumbBase64;
              info.LiveArtBase64 = lastLiveArtBase64;
            }
          } catch { }
          try {
            var pb = session.GetPlaybackInfo();
            if (pb != null) {
              info.IsPlaying = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
          } catch { }
          try {
            var tl = session.GetTimelineProperties();
            if (tl != null) {
              double start = tl.StartTime.TotalSeconds;
              double end = tl.EndTime.TotalSeconds;
              double pos = tl.Position.TotalSeconds;
              if (info.IsPlaying && tl.LastUpdatedTime > DateTimeOffset.MinValue) {
                double elapsed = (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalSeconds;
                if (elapsed > 0 && elapsed < 3600) pos += elapsed;
              }
              if (end > start) {
                info.DurationSec = Math.Max(0, end - start);
                info.PositionSec = Math.Max(0, Math.Min(info.DurationSec, pos - start));
              }
            }
          } catch { }
        }

        string sig = string.Format("{0}|{1}|{2}|{3}|{4}|{5:F0}|{6:F0}",
          info.HasSession, info.AppId, info.Title, info.Artist, info.IsPlaying,
          Math.Floor(info.PositionSec), Math.Floor(info.DurationSec));

        // Avoid snapping the progress bar back to old position while user is scrubbing or player is buffering.
        bool inSeekCooldown = (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastSeekTicks)) < TimeSpan.FromMilliseconds(1400).Ticks;
        if (inSeekCooldown && sig != lastSignature) {
          lock (stateLock) {
            if (lastState.HasSession && info.HasSession && lastState.Title == info.Title) return;
          }
        }

        lock (stateLock) { lastState = info; }
        if (forceEmit || sig != lastSignature) {
          lastSignature = sig;
          if (MediaChanged != null) MediaChanged(info);
        }
      } catch { }
    }

    public void HandleAction(string action, double positionSec) {
      if (disposed) return;
      if (action == "vol_up") { SendMediaKey(0xAF); return; }
      if (action == "vol_down") { SendMediaKey(0xAE); return; }
      if (action == "vol_mute") { SendMediaKey(0xAD); return; }

      if (action == "seek") {
        Interlocked.Exchange(ref lastSeekTicks, DateTime.UtcNow.Ticks);
        bool startWorker = false;
        lock (seekLock) {
          pendingSeekSec = Math.Max(0, positionSec);
          hasPendingSeek = true;
          if (!seekWorkerRunning) {
            seekWorkerRunning = true;
            startWorker = true;
          }
        }
        if (startWorker) ThreadPool.QueueUserWorkItem(_ => ProcessPendingSeeks());
        return;
      }

      ThreadPool.QueueUserWorkItem(_ => {
        try {
          if (manager == null) return;
          var session = manager.GetCurrentSession();
          if (session == null) {
            if (action == "play_pause") SendMediaKey(0xB3);
            else if (action == "next") SendMediaKey(0xB0);
            else if (action == "prev") SendMediaKey(0xB1);
            return;
          }
          if (action == "play_pause") {
            AwaitOp(session.TryTogglePlayPauseAsync(), 1000);
          } else if (action == "next") {
            AwaitOp(session.TrySkipNextAsync(), 1000);
          } else if (action == "prev") {
            AwaitOp(session.TrySkipPreviousAsync(), 1000);
          }
          Thread.Sleep(120);
          PollOnce(true);
        } catch { }
      });
    }

    void ProcessPendingSeeks() {
      while (!disposed) {
        double targetSec;
        lock (seekLock) {
          if (!hasPendingSeek) {
            seekWorkerRunning = false;
            return;
          }
          targetSec = pendingSeekSec;
          hasPendingSeek = false;
        }
        try {
          if (manager != null) {
            var session = manager.GetCurrentSession();
            if (session != null) {
              var tl = session.GetTimelineProperties();
              double start = tl != null ? tl.StartTime.TotalSeconds : 0;
              long ticks = (long)((start + targetSec) * 10000000.0);
              if (tl != null && tl.MaxSeekTime > tl.MinSeekTime) {
                long minT = tl.MinSeekTime.Ticks;
                long maxT = tl.MaxSeekTime.Ticks;
                if (ticks < minT) ticks = minT;
                if (ticks > maxT) ticks = maxT;
              }
              bool ok = AwaitOp(session.TryChangePlaybackPositionAsync(ticks), 1500);
              if (!ok) {
                Thread.Sleep(150);
                ok = AwaitOp(session.TryChangePlaybackPositionAsync(ticks), 1500);
              }
              if (DiagnosticLog != null) {
                DiagnosticLog(string.Format("SMTC seek {0:F1}s ({1}) -> {2}", targetSec, session.SourceAppUserModelId ?? "", ok ? "OK" : "Rejected"));
              }
            }
          }
          Interlocked.Exchange(ref lastSeekTicks, DateTime.UtcNow.Ticks);
          Thread.Sleep(80);
        } catch (Exception ex) {
          if (DiagnosticLog != null) DiagnosticLog("SMTC seek error: " + ex.Message);
        }
      }
    }

    static ImageCodecInfo GetJpegCodec() {
      var codecs = ImageCodecInfo.GetImageEncoders();
      for (int i = 0; i < codecs.Length; i++) {
        if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
      }
      return null;
    }

    static string BuildCompactLiveActivityArt(Image src, ImageCodecInfo jpegCodec) {
      if (src == null || src.Width <= 0 || src.Height <= 0) return "";
      int[] edges = new int[] { 64, 52, 44 };
      long[] qualities = new long[] { 54L, 46L, 38L };
      for (int i = 0; i < edges.Length; i++) {
        int edge = edges[i];
        using (var bmp = new Bitmap(edge, edge))
        using (var g = Graphics.FromImage(bmp))
        using (var ms = new MemoryStream()) {
          g.CompositingQuality = CompositingQuality.HighQuality;
          g.SmoothingMode = SmoothingMode.HighQuality;
          g.InterpolationMode = InterpolationMode.HighQualityBicubic;
          g.PixelOffsetMode = PixelOffsetMode.HighQuality;
          double scale = Math.Max((double)edge / src.Width, (double)edge / src.Height);
          int drawW = (int)Math.Round(src.Width * scale);
          int drawH = (int)Math.Round(src.Height * scale);
          int ox = (edge - drawW) / 2;
          int oy = (edge - drawH) / 2;
          g.DrawImage(src, ox, oy, drawW, drawH);
          if (jpegCodec != null) {
            using (var ep = new EncoderParameters(1)) {
              ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, qualities[i]);
              bmp.Save(ms, jpegCodec, ep);
            }
          } else {
            bmp.Save(ms, ImageFormat.Jpeg);
          }
          string b64 = Convert.ToBase64String(ms.ToArray());
          if (b64.Length <= 1900) return b64;
        }
      }
      return "";
    }

    static string ReadThumbnailDataUrl(IRandomAccessStreamReference thumbRef, out string liveArtBase64) {
      liveArtBase64 = "";
      if (thumbRef == null) return "";
      try {
        using (var stream = AwaitOp(thumbRef.OpenReadAsync(), 1200)) {
          if (stream == null || stream.Size == 0 || stream.Size > 8 * 1024 * 1024) return "";
          uint size = (uint)stream.Size;
          using (var reader = new DataReader(stream.GetInputStreamAt(0))) {
            uint loaded = AwaitOp(reader.LoadAsync(size), 1200);
            if (loaded == 0) return "";
            byte[] raw = new byte[loaded];
            reader.ReadBytes(raw);
            using (var msIn = new MemoryStream(raw))
            using (var img = Image.FromStream(msIn)) {
              var jpegCodec = GetJpegCodec();
              liveArtBase64 = BuildCompactLiveActivityArt(img, jpegCodec);
              int maxDim = 512;
              int w = img.Width, h = img.Height;
              if (w <= 0 || h <= 0) return "";
              double scale = Math.Min(1.0, (double)maxDim / Math.Max(w, h));
              int nw = Math.Max(1, (int)Math.Round(w * scale));
              int nh = Math.Max(1, (int)Math.Round(h * scale));
              using (var bmp = new Bitmap(nw, nh))
              using (var g = Graphics.FromImage(bmp))
              using (var msOut = new MemoryStream()) {
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, 0, 0, nw, nh);
                if (jpegCodec != null) {
                  using (var encParams = new EncoderParameters(1)) {
                    encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
                    bmp.Save(msOut, jpegCodec, encParams);
                  }
                } else {
                  bmp.Save(msOut, ImageFormat.Jpeg);
                }
                return "data:image/jpeg;base64," + Convert.ToBase64String(msOut.ToArray());
              }
            }
          }
        }
      } catch {
        return "";
      }
    }

    static T AwaitOp<T>(IAsyncOperation<T> op, int timeoutMs) {
      if (op == null) return default(T);
      if (op.Status == AsyncStatus.Completed) return op.GetResults();
      var ev = new ManualResetEventSlim(false);
      op.Completed = (info, status) => { ev.Set(); };
      if (op.Status == AsyncStatus.Completed) return op.GetResults();
      ev.Wait(timeoutMs);
      if (op.Status == AsyncStatus.Completed) return op.GetResults();
      return default(T);
    }

    static void SendMediaKey(ushort vk) {
      var inputs = new Input[2];
      inputs[0].type = 1; inputs[0].data.keyboard.key = vk;
      inputs[1].type = 1; inputs[1].data.keyboard.key = vk; inputs[1].data.keyboard.flags = 2;
      SendInput(2, inputs, Marshal.SizeOf(typeof(Input)));
    }

    public void Dispose() {
      disposed = true;
      if (pollTimer != null) pollTimer.Dispose();
    }
  }
}
