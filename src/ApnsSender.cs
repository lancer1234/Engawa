using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RemoteInputBridge {
  public sealed class ApnsConfig {
    public const string DefaultRelayUrl = "https://remote-input-relay.danny950811.workers.dev";

    public string RelayUrl = DefaultRelayUrl;
    public string RelayClientKey = "";
    public string KeyId = "";
    public string TeamId = "";
    public string BundleId = "com.lancer1234.RemoteInputBridge";
    public string P8Path = "";
    public string DeviceToken = "";
    public string ActivityToken = "";
    public bool UseSandbox = false;

    public bool IsRelayMode {
      get { return !string.IsNullOrWhiteSpace(RelayUrl); }
    }

    public bool IsReady {
      get {
        if (IsRelayMode) return true;
        return !string.IsNullOrWhiteSpace(KeyId) &&
               !string.IsNullOrWhiteSpace(TeamId) &&
               !string.IsNullOrWhiteSpace(BundleId) &&
               !string.IsNullOrWhiteSpace(P8Path) &&
               File.Exists(P8Path);
      }
    }

    public static string FindConfigPath() {
      string baseDir = AppDomain.CurrentDomain.BaseDirectory;
      string localPath = Path.Combine(baseDir, "apns.json");
      if (File.Exists(localPath)) return localPath;
      try {
        DirectoryInfo parent = Directory.GetParent(baseDir.TrimEnd('\\', '/'));
        if (parent != null) {
          string parentPath = Path.Combine(parent.FullName, "apns.json");
          if (File.Exists(parentPath)) return parentPath;
        }
      } catch { }
      return localPath;
    }

    public bool LoadFromFile(string path, out string statusMessage) {
      statusMessage = "";
      if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) {
        RelayUrl = DefaultRelayUrl;
        statusMessage = string.Format("已啟用預設 Push Relay 模式（{0}, Sandbox={1}）。", RelayUrl, UseSandbox ? "true" : "false");
        return true;
      }
      try {
        string json = File.ReadAllText(path, Encoding.UTF8);
        RelayUrl = ReadString(json, "relayUrl").TrimEnd('/');
        RelayClientKey = ReadString(json, "relayClientKey");
        KeyId = ReadString(json, "keyId");
        TeamId = ReadString(json, "teamId");
        BundleId = ReadString(json, "bundleId");
        string rawP8 = ReadString(json, "p8Path");
        if (!string.IsNullOrWhiteSpace(rawP8) && !Path.IsPathRooted(rawP8)) {
          string dir = Path.GetDirectoryName(path) ?? AppDomain.CurrentDomain.BaseDirectory;
          P8Path = Path.GetFullPath(Path.Combine(dir, rawP8));
        } else {
          P8Path = rawP8;
        }
        string dev = ReadString(json, "deviceToken");
        if (!string.IsNullOrWhiteSpace(dev)) DeviceToken = dev;
        string act = ReadString(json, "activityToken");
        if (!string.IsNullOrWhiteSpace(act)) ActivityToken = act;
        UseSandbox = ReadBool(json, "useSandbox", true);

        if (IsRelayMode) {
          statusMessage = string.Format("已載入 Push Relay 模式（{0}, Sandbox={1}）。", RelayUrl, UseSandbox ? "true" : "false");
          return true;
        }
        if (IsReady) {
          statusMessage = string.Format("已載入本地 APNs 模式（BundleId={0}, Sandbox={1}）。", BundleId, UseSandbox ? "true" : "false");
          return true;
        }
        statusMessage = "已讀取 apns.json，但未設定 relayUrl 且找不到 .p8 金鑰檔：" + P8Path;
        return false;
      } catch (Exception ex) {
        statusMessage = "讀取 apns.json 失敗：" + ex.Message;
        return false;
      }
    }

    static string ReadString(string json, string key) {
      var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
      if (!m.Success) return "";
      return m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"");
    }

    static bool ReadBool(string json, string key, bool fallback) {
      var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
      if (!m.Success) return fallback;
      return string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
    }
  }

  public sealed class ApnsSender {
    string cachedJwt;
    long jwtIssuedAt;

    static string Base64Url(byte[] data) {
      return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    string GetJwt(ApnsConfig cfg) {
      long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
      if (cachedJwt != null && (now - jwtIssuedAt) < 2400) return cachedJwt;

      string pem = File.ReadAllText(cfg.P8Path, Encoding.UTF8)
        .Replace("-----BEGIN PRIVATE KEY-----", "")
        .Replace("-----END PRIVATE KEY-----", "")
        .Replace("\r", "").Replace("\n", "").Trim();
      byte[] pkcs8 = Convert.FromBase64String(pem);

      string headerJson = string.Format("{{\"alg\":\"ES256\",\"kid\":\"{0}\"}}", cfg.KeyId);
      string claimsJson = string.Format("{{\"iss\":\"{0}\",\"iat\":{1}}}", cfg.TeamId, now);
      string unsignedJwt = Base64Url(Encoding.UTF8.GetBytes(headerJson)) + "." + Base64Url(Encoding.UTF8.GetBytes(claimsJson));

      using (var key = CngKey.Import(pkcs8, CngKeyBlobFormat.Pkcs8PrivateBlob))
      using (var ecdsa = new ECDsaCng(key)) {
        ecdsa.HashAlgorithm = CngAlgorithm.Sha256;
        byte[] sig = ecdsa.SignData(Encoding.UTF8.GetBytes(unsignedJwt));
        cachedJwt = unsignedJwt + "." + Base64Url(sig);
        jwtIssuedAt = now;
        return cachedJwt;
      }
    }

    public bool SendAlert(ApnsConfig cfg, string title, string body, string sessionId, out string output) {
      output = "";
      if (!cfg.IsReady || string.IsNullOrWhiteSpace(cfg.DeviceToken)) {
        output = "APNs 尚未設定完成（需 Relay 或 .p8 金鑰與 Device Token）";
        return false;
      }
      if (cfg.IsRelayMode) {
        string relayJson = string.Format(
          "{{\"deviceToken\":\"{0}\",\"title\":\"{1}\",\"body\":\"{2}\",\"sessionId\":\"{3}\",\"sandbox\":{4}}}",
          WsServer.EscapeJson(cfg.DeviceToken),
          WsServer.EscapeJson(title),
          WsServer.EscapeJson(body),
          WsServer.EscapeJson(sessionId),
          cfg.UseSandbox ? "true" : "false"
        );
        return PostRelay(cfg, "/push/alert", relayJson, out output);
      }
      string payload = string.Format(
        "{{\"aps\":{{\"alert\":{{\"title\":\"{0}\",\"body\":\"{1}\"}},\"sound\":\"default\",\"interruption-level\":\"time-sensitive\"}},\"sessionId\":\"{2}\"}}",
        WsServer.EscapeJson(title), WsServer.EscapeJson(body), WsServer.EscapeJson(sessionId)
      );
      return PostApns(cfg, cfg.DeviceToken, "alert", cfg.BundleId, payload, out output);
    }

    public bool SendShareAlert(ApnsConfig cfg, string title, string body, string shareId, out string output) {
      output = "";
      if (!cfg.IsReady || string.IsNullOrWhiteSpace(cfg.DeviceToken)) {
        output = "APNs 尚未設定完成（需 Relay 或 .p8 金鑰與 Device Token）";
        return false;
      }
      if (cfg.IsRelayMode) {
        string relayJson = string.Format(
          "{{\"deviceToken\":\"{0}\",\"title\":\"{1}\",\"body\":\"{2}\",\"sessionId\":\"{3}\",\"mode\":\"share\",\"kind\":\"share\",\"sandbox\":{4}}}",
          WsServer.EscapeJson(cfg.DeviceToken),
          WsServer.EscapeJson(title),
          WsServer.EscapeJson(body),
          WsServer.EscapeJson(shareId),
          cfg.UseSandbox ? "true" : "false"
        );
        return PostRelay(cfg, "/push/alert", relayJson, out output);
      }
      string payload = string.Format(
        "{{\"aps\":{{\"alert\":{{\"title\":\"{0}\",\"body\":\"{1}\"}},\"sound\":\"default\",\"interruption-level\":\"time-sensitive\"}},\"kind\":\"share\",\"shareId\":\"{2}\"}}",
        WsServer.EscapeJson(title), WsServer.EscapeJson(body), WsServer.EscapeJson(shareId)
      );
      return PostApns(cfg, cfg.DeviceToken, "alert", cfg.BundleId, payload, out output);
    }

    public bool SendLiveActivityUpdate(ApnsConfig cfg, string appName, string fieldName, out string output) {
      return SendLiveActivityUpdate(cfg, "input", appName, fieldName, null, null, null, null, null, null, null, null, null, null, out output);
    }

    public bool SendLiveActivityUpdate(
      ApnsConfig cfg,
      string mode,
      string appName,
      string fieldName,
      string mediaTitle,
      string mediaArtist,
      bool? isPlaying,
      bool? isLive,
      string mediaArtBase64,
      double? positionSec,
      double? durationSec,
      string shareTitle,
      string shareSubtitle,
      bool? shareIsFile,
      out string output
    ) {
      output = "";
      if (!cfg.IsReady || string.IsNullOrWhiteSpace(cfg.ActivityToken)) {
        output = "Live Activity Token 尚未註冊";
        return false;
      }
      string safeMode = (mode == "media" || mode == "share") ? mode : "input";
      var inv = System.Globalization.CultureInfo.InvariantCulture;
      if (cfg.IsRelayMode) {
        var sb = new StringBuilder();
        sb.Append("{\"activityToken\":\"").Append(WsServer.EscapeJson(cfg.ActivityToken)).Append("\"");
        sb.Append(",\"mode\":\"").Append(safeMode).Append("\"");
        sb.Append(",\"appName\":\"").Append(WsServer.EscapeJson(appName ?? "")).Append("\"");
        sb.Append(",\"fieldName\":\"").Append(WsServer.EscapeJson(fieldName ?? "")).Append("\"");
        if (safeMode == "media") {
          if (!string.IsNullOrEmpty(mediaTitle)) sb.Append(",\"mediaTitle\":\"").Append(WsServer.EscapeJson(mediaTitle)).Append("\"");
          if (!string.IsNullOrEmpty(mediaArtist)) sb.Append(",\"mediaArtist\":\"").Append(WsServer.EscapeJson(mediaArtist)).Append("\"");
          if (isPlaying.HasValue) sb.Append(",\"isPlaying\":").Append(isPlaying.Value ? "true" : "false");
          if (isLive.HasValue) sb.Append(",\"isLive\":").Append(isLive.Value ? "true" : "false");
          if (!string.IsNullOrEmpty(mediaArtBase64) && mediaArtBase64.Length <= 2200) {
            sb.Append(",\"mediaArtBase64\":\"").Append(WsServer.EscapeJson(mediaArtBase64)).Append("\"");
          }
          if (positionSec.HasValue && !double.IsNaN(positionSec.Value) && !double.IsInfinity(positionSec.Value)) {
            sb.Append(",\"positionSec\":").Append(positionSec.Value.ToString("0.##", inv));
          }
          if (durationSec.HasValue && !double.IsNaN(durationSec.Value) && !double.IsInfinity(durationSec.Value)) {
            sb.Append(",\"durationSec\":").Append(durationSec.Value.ToString("0.##", inv));
          }
        } else if (safeMode == "share") {
          if (!string.IsNullOrEmpty(shareTitle)) sb.Append(",\"shareTitle\":\"").Append(WsServer.EscapeJson(shareTitle)).Append("\"");
          if (!string.IsNullOrEmpty(shareSubtitle)) sb.Append(",\"shareSubtitle\":\"").Append(WsServer.EscapeJson(shareSubtitle)).Append("\"");
          if (shareIsFile.HasValue) sb.Append(",\"shareIsFile\":").Append(shareIsFile.Value ? "true" : "false");
        }
        sb.Append(",\"sandbox\":").Append(cfg.UseSandbox ? "true" : "false").Append("}");
        return PostRelay(cfg, "/push/liveactivity", sb.ToString(), out output);
      }

      long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
      var cs = new StringBuilder();
      cs.Append("{\"appName\":\"").Append(WsServer.EscapeJson(appName ?? "")).Append("\"");
      cs.Append(",\"fieldName\":\"").Append(WsServer.EscapeJson(fieldName ?? "")).Append("\"");
      cs.Append(",\"mode\":\"").Append(safeMode).Append("\"");
      if (safeMode == "media") {
        if (!string.IsNullOrEmpty(mediaTitle)) cs.Append(",\"mediaTitle\":\"").Append(WsServer.EscapeJson(mediaTitle)).Append("\"");
        if (!string.IsNullOrEmpty(mediaArtist)) cs.Append(",\"mediaArtist\":\"").Append(WsServer.EscapeJson(mediaArtist)).Append("\"");
        if (isPlaying.HasValue) cs.Append(",\"isPlaying\":").Append(isPlaying.Value ? "true" : "false");
        if (isLive.HasValue) cs.Append(",\"isLive\":").Append(isLive.Value ? "true" : "false");
        if (!string.IsNullOrEmpty(mediaArtBase64) && mediaArtBase64.Length <= 2200) {
          cs.Append(",\"mediaArtBase64\":\"").Append(WsServer.EscapeJson(mediaArtBase64)).Append("\"");
        }
        if (durationSec.HasValue && durationSec.Value > 0 && durationSec.Value <= 86400 && positionSec.HasValue) {
          double clampedPos = Math.Max(0, Math.Min(durationSec.Value, positionSec.Value));
          double prog = Math.Max(0, Math.Min(1, clampedPos / durationSec.Value));
          cs.Append(",\"mediaProgress\":").Append(prog.ToString("0.###", inv));
          if (isPlaying.HasValue && isPlaying.Value) {
            double nowApple = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0) - 978307200.0;
            cs.Append(",\"mediaStartDate\":").Append((nowApple - clampedPos).ToString("0.##", inv));
            cs.Append(",\"mediaEndDate\":").Append((nowApple + Math.Max(1.0, durationSec.Value - clampedPos)).ToString("0.##", inv));
          }
        }
      } else if (safeMode == "share") {
        if (!string.IsNullOrEmpty(shareTitle)) cs.Append(",\"shareTitle\":\"").Append(WsServer.EscapeJson(shareTitle)).Append("\"");
        if (!string.IsNullOrEmpty(shareSubtitle)) cs.Append(",\"shareSubtitle\":\"").Append(WsServer.EscapeJson(shareSubtitle)).Append("\"");
        if (shareIsFile.HasValue) cs.Append(",\"shareIsFile\":").Append(shareIsFile.Value ? "true" : "false");
      }
      cs.Append("}");
      string payload = string.Format(
        "{{\"aps\":{{\"timestamp\":{0},\"event\":\"update\",\"content-state\":{1}}}}}",
        ts, cs.ToString()
      );
      return PostApns(cfg, cfg.ActivityToken, "liveactivity", cfg.BundleId + ".push-type.liveactivity", payload, out output);
    }

    bool PostRelay(ApnsConfig cfg, string endpoint, string jsonBody, out string output) {
      try {
        string url = cfg.RelayUrl + endpoint;
        string clientHeader = string.IsNullOrWhiteSpace(cfg.RelayClientKey)
          ? ""
          : string.Format(" -H \"x-bridge-client: {0}\"", cfg.RelayClientKey);
        var psi = new ProcessStartInfo {
          FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe"),
          Arguments = string.Format(
            "-sS -i -X POST \"{0}\" -H \"content-type: application/json; charset=utf-8\"{1} --data-binary @-",
            url, clientHeader
          ),
          UseShellExecute = false,
          RedirectStandardInput = true,
          RedirectStandardOutput = true,
          RedirectStandardError = true,
          StandardOutputEncoding = Encoding.UTF8,
          StandardErrorEncoding = Encoding.UTF8,
          CreateNoWindow = true
        };
        using (var p = Process.Start(psi)) {
          byte[] utf8 = new UTF8Encoding(false).GetBytes(jsonBody);
          p.StandardInput.BaseStream.Write(utf8, 0, utf8.Length);
          p.StandardInput.BaseStream.Flush();
          p.StandardInput.Close();
          string stdout = p.StandardOutput.ReadToEnd();
          string stderr = p.StandardError.ReadToEnd();
          p.WaitForExit(10000);
          output = (stdout + "\n" + stderr).Trim();
          return p.ExitCode == 0 && (output.Contains("200 OK") || output.Contains("HTTP/2 200") || output.Contains("HTTP/1.1 200"));
        }
      } catch (Exception ex) {
        output = ex.Message;
        return false;
      }
    }

    bool PostApns(ApnsConfig cfg, string token, string pushType, string topic, string jsonBody, out string output) {
      try {
        string jwt = GetJwt(cfg);
        string host = cfg.UseSandbox ? "https://api.sandbox.push.apple.com" : "https://api.push.apple.com";
        string url = host + "/3/device/" + token.Trim();
        var psi = new ProcessStartInfo {
          FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe"),
          Arguments = string.Format(
            "-sS -i --http2 -X POST \"{0}\" -H \"authorization: bearer {1}\" -H \"apns-topic: {2}\" -H \"apns-push-type: {3}\" -H \"apns-priority: 10\" --data-binary @-",
            url, jwt, topic, pushType
          ),
          UseShellExecute = false,
          RedirectStandardInput = true,
          RedirectStandardOutput = true,
          RedirectStandardError = true,
          StandardOutputEncoding = Encoding.UTF8,
          StandardErrorEncoding = Encoding.UTF8,
          CreateNoWindow = true
        };
        using (var p = Process.Start(psi)) {
          byte[] utf8 = new UTF8Encoding(false).GetBytes(jsonBody);
          p.StandardInput.BaseStream.Write(utf8, 0, utf8.Length);
          p.StandardInput.BaseStream.Flush();
          p.StandardInput.Close();
          string stdout = p.StandardOutput.ReadToEnd();
          string stderr = p.StandardError.ReadToEnd();
          p.WaitForExit(10000);
          output = (stdout + "\n" + stderr).Trim();
          return p.ExitCode == 0 && output.Contains("200");
        }
      } catch (Exception ex) {
        output = ex.Message;
        return false;
      }
    }
  }
}
