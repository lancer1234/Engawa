using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RemoteInputBridge {
  public sealed class WsServer : IDisposable {
    sealed class ClientConn {
      public TcpClient Tcp;
      public NetworkStream Stream;
      public readonly object SendLock = new object();
      public bool Alive = true;
    }

    public sealed class SharedFileEntry {
      public string Id;
      public string FilePath;
      public string FileName;
      public long Size;
    }

    sealed class PairRequestEntry {
      public string Id;
      public string DeviceName;
      public string Status; // pending | approved | rejected
      public DateTime CreatedUtc;
    }

    readonly int port;
    readonly string token;
    readonly Func<string> htmlProvider;
    readonly List<ClientConn> clients = new List<ClientConn>();
    readonly object clientsLock = new object();
    readonly Dictionary<string, SharedFileEntry> sharedFiles = new Dictionary<string, SharedFileEntry>();
    readonly List<string> sharedFileOrder = new List<string>();
    readonly object filesLock = new object();
    readonly Dictionary<string, PairRequestEntry> pairRequests = new Dictionary<string, PairRequestEntry>();
    readonly object pairLock = new object();
    byte[] latestClipboardImageBytes;
    string latestClipboardImageId = "";
    string latestClipboardImageMime = "image/png";
    readonly object clipboardImageLock = new object();
    TcpListener listener;
    Thread acceptThread;
    volatile bool running;

    public event Action<string, string> TextReceived;
    public event Action<string> KeyActionReceived;
    public event Action<string, string, bool?> ApnsTokenReceived;
    public event Action<string, double> MediaActionReceived;
    public event Action<string, ushort, double, double, double, double, double, double> GamepadStateReceived;
    public event Action GamepadDisconnectReceived;
    public event Action<string, int, int> MouseActionReceived;
    public event Action<string> LocalShareRequested;
    public event Action<string, long> FileUploaded;
    public event Action<string> UrlUploaded;
    public event Action<string, string> PairRequested;
    public Func<string> ReceiveFolderProvider;
    public event Action<int> ClientCountChanged;

    public int ClientCount { get { lock (clientsLock) return clients.Count; } }

    public WsServer(int port, string token, Func<string> htmlProvider) {
      this.port = port;
      this.token = token;
      this.htmlProvider = htmlProvider;
    }

    public void Start() {
      running = true;
      listener = new TcpListener(IPAddress.Any, port);
      listener.Start();
      acceptThread = new Thread(AcceptLoop) { IsBackground = true };
      acceptThread.Start();
    }

    void AcceptLoop() {
      while (running) {
        try {
          var tcp = listener.AcceptTcpClient();
          ThreadPool.QueueUserWorkItem(_ => HandleClient(tcp));
        } catch {
          if (!running) break;
        }
      }
    }

    void HandleClient(TcpClient tcp) {
      NetworkStream stream = null;
      ClientConn conn = null;
      try {
        tcp.NoDelay = true;
        tcp.ReceiveTimeout = 5000;
        stream = tcp.GetStream();
        string header = ReadHttpHeader(stream);
        if (string.IsNullOrEmpty(header)) { tcp.Close(); return; }

        string firstLine = header.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
        bool isWs = header.IndexOf("Upgrade: websocket", StringComparison.OrdinalIgnoreCase) >= 0;

        if (!isWs) {
          ServeHttp(tcp, stream, firstLine, header);
          tcp.Close();
          return;
        }

        // Validate pairing token in query string (?token=...)
        var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
        string reqPath = mPath.Success ? mPath.Groups[1].Value : "/";
        string reqToken = ExtractQueryParam(reqPath, "token");
        if (!string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
          byte[] err = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\nConnection: close\r\n\r\n");
          stream.Write(err, 0, err.Length);
          tcp.Close();
          return;
        }

        var mKey = Regex.Match(header, @"Sec-WebSocket-Key:\s*(.+)", RegexOptions.IgnoreCase);
        if (!mKey.Success) { tcp.Close(); return; }
        string secKey = mKey.Groups[1].Value.Trim();
        string acceptKey;
        using (var sha1 = SHA1.Create()) {
          byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(secKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"));
          acceptKey = Convert.ToBase64String(hash);
        }

        string handshake =
          "HTTP/1.1 101 Switching Protocols\r\n" +
          "Upgrade: websocket\r\n" +
          "Connection: Upgrade\r\n" +
          "Sec-WebSocket-Accept: " + acceptKey + "\r\n\r\n";
        byte[] hsBytes = Encoding.ASCII.GetBytes(handshake);
        stream.Write(hsBytes, 0, hsBytes.Length);

        conn = new ClientConn { Tcp = tcp, Stream = stream };
        lock (clientsLock) clients.Add(conn);
        if (ClientCountChanged != null) ClientCountChanged(ClientCount);

        tcp.ReceiveTimeout = 0;
        ReadWsFrames(conn);
      } catch {
      } finally {
        if (conn != null) {
          conn.Alive = false;
          lock (clientsLock) clients.Remove(conn);
          if (ClientCountChanged != null) ClientCountChanged(ClientCount);
        }
        try { if (stream != null) stream.Close(); } catch { }
        try { tcp.Close(); } catch { }
      }
    }

    public SharedFileEntry RegisterSharedFile(string filePath) {
      var fi = new FileInfo(filePath);
      if (!fi.Exists) return null;
      string id = Guid.NewGuid().ToString("N").Substring(0, 10);
      var entry = new SharedFileEntry {
        Id = id,
        FilePath = fi.FullName,
        FileName = fi.Name,
        Size = fi.Length
      };
      lock (filesLock) {
        sharedFiles[id] = entry;
        sharedFileOrder.Add(id);
        while (sharedFileOrder.Count > 100) {
          string oldest = sharedFileOrder[0];
          sharedFileOrder.RemoveAt(0);
          sharedFiles.Remove(oldest);
        }
      }
      return entry;
    }

    public string RegisterClipboardImage(byte[] rawBytes, string mime = "image/png") {
      if (rawBytes == null || rawBytes.Length == 0) return "";
      string id = Guid.NewGuid().ToString("N").Substring(0, 10);
      lock (clipboardImageLock) {
        latestClipboardImageBytes = rawBytes;
        latestClipboardImageId = id;
        latestClipboardImageMime = string.IsNullOrEmpty(mime) ? "image/png" : mime;
      }
      return id;
    }

    public void ResolvePairRequest(string requestId, bool approved) {
      if (string.IsNullOrEmpty(requestId)) return;
      lock (pairLock) {
        PairRequestEntry entry;
        if (pairRequests.TryGetValue(requestId, out entry)) {
          entry.Status = approved ? "approved" : "rejected";
        }
      }
    }

    void ServeHttp(TcpClient tcp, NetworkStream stream, string firstLine, string reqHeader) {
      if (firstLine.IndexOf("/pair-request", StringComparison.OrdinalIgnoreCase) >= 0) {
        HandlePairRequest(stream, firstLine, reqHeader);
        return;
      }
      if (firstLine.IndexOf("GET /pair-status", StringComparison.OrdinalIgnoreCase) >= 0) {
        HandlePairStatus(stream, firstLine);
        return;
      }
      if (firstLine.IndexOf("/open-url", StringComparison.OrdinalIgnoreCase) >= 0) {
        HandleOpenUrl(stream, firstLine, reqHeader);
        return;
      }
      if (firstLine.IndexOf("POST /upload", StringComparison.OrdinalIgnoreCase) >= 0) {
        HandleFileUpload(tcp, stream, firstLine, reqHeader);
        return;
      }

      if (firstLine.IndexOf("GET /local-send", StringComparison.OrdinalIgnoreCase) >= 0) {
        var remoteEp = tcp.Client.RemoteEndPoint as IPEndPoint;
        if (remoteEp == null || !IPAddress.IsLoopback(remoteEp.Address)) {
          WriteSimpleResponse(stream, "403 Forbidden", "text/plain", "Forbidden");
          return;
        }
        var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
        string reqPath = mPath.Success ? mPath.Groups[1].Value : "/local-send";
        string reqToken = ExtractQueryParam(reqPath, "token");
        bool isChromeExt = reqHeader != null && Regex.IsMatch(reqHeader, @"^Origin:\s*chrome-extension://", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!isChromeExt && !string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
          WriteSimpleResponse(stream, "403 Forbidden", "text/plain", "Forbidden");
          return;
        }
        string target = ExtractQueryParam(reqPath, "target");
        if (!string.IsNullOrEmpty(target) && LocalShareRequested != null) {
          LocalShareRequested(target);
        }
        WriteSimpleResponse(stream, "200 OK", "application/json", "{\"ok\":true}");
        return;
      }

      if (firstLine.IndexOf("GET /file", StringComparison.OrdinalIgnoreCase) >= 0) {
        var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
        string reqPath = mPath.Success ? mPath.Groups[1].Value : "/file";
        string reqToken = ExtractQueryParam(reqPath, "token");
        if (!string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
          WriteSimpleResponse(stream, "403 Forbidden", "text/plain", "Forbidden");
          return;
        }
        string id = ExtractQueryParam(reqPath, "id");
        SharedFileEntry entry = null;
        if (!string.IsNullOrEmpty(id)) {
          lock (filesLock) { sharedFiles.TryGetValue(id, out entry); }
        }
        if (entry == null || !File.Exists(entry.FilePath)) {
          WriteSimpleResponse(stream, "404 Not Found", "text/plain", "File not found");
          return;
        }
        try {
          using (var fs = new FileStream(entry.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
            string encodedName = Uri.EscapeDataString(entry.FileName);
            string hdr =
              "HTTP/1.1 200 OK\r\n" +
              "Content-Type: application/octet-stream\r\n" +
              "Content-Disposition: attachment; filename*=UTF-8''" + encodedName + "\r\n" +
              "Content-Length: " + fs.Length + "\r\n" +
              "Connection: close\r\n\r\n";
            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
            stream.Write(hdrBytes, 0, hdrBytes.Length);
            byte[] buf = new byte[65536];
            int read;
            while ((read = fs.Read(buf, 0, buf.Length)) > 0) {
              stream.Write(buf, 0, read);
            }
          }
        } catch { }
        return;
      }

      if (firstLine.IndexOf("GET /clipboard-image", StringComparison.OrdinalIgnoreCase) >= 0) {
        var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
        string reqPath = mPath.Success ? mPath.Groups[1].Value : "/clipboard-image";
        string reqToken = ExtractQueryParam(reqPath, "token");
        if (!string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
          WriteSimpleResponse(stream, "403 Forbidden", "text/plain", "Forbidden");
          return;
        }
        string reqId = ExtractQueryParam(reqPath, "id");
        byte[] data;
        string mime;
        lock (clipboardImageLock) {
          if (latestClipboardImageBytes == null || latestClipboardImageBytes.Length == 0 ||
              (!string.IsNullOrEmpty(reqId) && !string.Equals(reqId, latestClipboardImageId, StringComparison.Ordinal))) {
            WriteSimpleResponse(stream, "404 Not Found", "text/plain", "Image not found");
            return;
          }
          data = latestClipboardImageBytes;
          mime = latestClipboardImageMime;
        }
        try {
          string hdr =
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: " + mime + "\r\n" +
            "Content-Length: " + data.Length + "\r\n" +
            "Connection: close\r\n\r\n";
          byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
          stream.Write(hdrBytes, 0, hdrBytes.Length);
          int offset = 0;
          while (offset < data.Length) {
            int chunk = Math.Min(65536, data.Length - offset);
            stream.Write(data, offset, chunk);
            offset += chunk;
          }
        } catch { }
        return;
      }

      if (firstLine.IndexOf("GET /health", StringComparison.OrdinalIgnoreCase) >= 0) {
        var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
        string reqPath = mPath.Success ? mPath.Groups[1].Value : "/health";
        string reqToken = ExtractQueryParam(reqPath, "token");
        string hostName = Environment.MachineName ?? "Windows PC";
        string json;
        if (reqToken != null) {
          bool matched = !string.IsNullOrEmpty(token) && string.Equals(reqToken, token, StringComparison.Ordinal);
          json = string.Format("{{\"ok\":true,\"name\":\"{0}\",\"tokenMatch\":{1}}}", EscapeJson(hostName), matched ? "true" : "false");
        } else {
          json = string.Format("{{\"ok\":true,\"name\":\"{0}\"}}", EscapeJson(hostName));
        }
        byte[] ok = Encoding.UTF8.GetBytes(json);
        string hdr = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + ok.Length + "\r\nConnection: close\r\n\r\n";
        byte[] hBytes = Encoding.ASCII.GetBytes(hdr);
        stream.Write(hBytes, 0, hBytes.Length);
        stream.Write(ok, 0, ok.Length);
        return;
      }
      string html = htmlProvider != null ? htmlProvider() : "<html><body>RemoteInputBridge Ready</body></html>";
      byte[] body = Encoding.UTF8.GetBytes(html);
      string header =
        "HTTP/1.1 200 OK\r\n" +
        "Content-Type: text/html; charset=utf-8\r\n" +
        "Cache-Control: no-store\r\n" +
        "Content-Length: " + body.Length + "\r\n" +
        "Connection: close\r\n\r\n";
      byte[] hb = Encoding.ASCII.GetBytes(header);
      stream.Write(hb, 0, hb.Length);
      stream.Write(body, 0, body.Length);
    }

    void HandleFileUpload(TcpClient tcp, NetworkStream stream, string firstLine, string reqHeader) {
      var mPath = Regex.Match(firstLine, @"POST\s+([^\s]+)");
      string reqPath = mPath.Success ? mPath.Groups[1].Value : "/upload";
      string reqToken = ExtractQueryParam(reqPath, "token");
      if (!string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
        WriteSimpleResponse(stream, "403 Forbidden", "application/json", "{\"ok\":false,\"error\":\"Forbidden\"}");
        return;
      }

      long contentLength = -1;
      var mLen = Regex.Match(reqHeader ?? "", @"^Content-Length:\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
      if (mLen.Success) long.TryParse(mLen.Groups[1].Value, out contentLength);
      if (contentLength < 0) {
        WriteSimpleResponse(stream, "411 Length Required", "application/json", "{\"ok\":false,\"error\":\"Content-Length required\"}");
        return;
      }

      string rawName = ExtractQueryParam(reqPath, "name");
      if (string.IsNullOrWhiteSpace(rawName)) {
        var mName = Regex.Match(reqHeader ?? "", @"^X-File-Name:\s*(.+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (mName.Success) {
          try { rawName = Uri.UnescapeDataString(mName.Groups[1].Value.Trim()); }
          catch { rawName = mName.Groups[1].Value.Trim(); }
        }
      }

      string safeName = SanitizeFileName(rawName);
      string dir = ReceiveFolderProvider != null ? ReceiveFolderProvider() : null;
      if (string.IsNullOrWhiteSpace(dir)) {
        dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Engawa");
      }
      Directory.CreateDirectory(dir);
      string destPath = GetUniqueFilePath(dir, safeName);

      long received = 0;
      bool completed = false;
      try {
        tcp.ReceiveTimeout = 60000;
        using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
          byte[] buf = new byte[65536];
          while (received < contentLength) {
            int toRead = (int)Math.Min(buf.Length, contentLength - received);
            int r = stream.Read(buf, 0, toRead);
            if (r <= 0) break;
            fs.Write(buf, 0, r);
            received += r;
          }
        }
        completed = (received == contentLength);
      } catch {
        completed = false;
      }

      if (!completed) {
        try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
        WriteSimpleResponse(stream, "400 Bad Request", "application/json", "{\"ok\":false,\"error\":\"Incomplete upload\"}");
        return;
      }

      string finalName = Path.GetFileName(destPath);
      if (safeName.StartsWith("Shared_Link_", StringComparison.OrdinalIgnoreCase) &&
          safeName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) &&
          received > 0 && received <= 4096) {
        try {
          string linkText = File.ReadAllText(destPath, Encoding.UTF8).Trim();
          if ((linkText.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               linkText.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) &&
              linkText.IndexOf('\n') < 0 && linkText.IndexOf(' ') < 0) {
            try { File.Delete(destPath); } catch { }
            string urlResp = string.Format("{{\"ok\":true,\"kind\":\"url\",\"url\":\"{0}\"}}", EscapeJson(linkText));
            WriteSimpleResponse(stream, "200 OK", "application/json", urlResp);
            if (UrlUploaded != null) UrlUploaded(linkText);
            return;
          }
        } catch { }
      }

      string okJson = string.Format(
        "{{\"ok\":true,\"fileName\":\"{0}\",\"size\":{1},\"savedPath\":\"{2}\"}}",
        EscapeJson(finalName),
        received,
        EscapeJson(destPath)
      );
      WriteSimpleResponse(stream, "200 OK", "application/json", okJson);
      if (FileUploaded != null) FileUploaded(destPath, received);
    }

    void HandleOpenUrl(NetworkStream stream, string firstLine, string reqHeader) {
      var mPath = Regex.Match(firstLine, @"(?:GET|POST)\s+([^\s]+)");
      string reqPath = mPath.Success ? mPath.Groups[1].Value : "/open-url";
      string reqToken = ExtractQueryParam(reqPath, "token");
      if (!string.IsNullOrEmpty(token) && !string.Equals(reqToken, token, StringComparison.Ordinal)) {
        WriteSimpleResponse(stream, "403 Forbidden", "application/json", "{\"ok\":false,\"error\":\"Forbidden\"}");
        return;
      }
      string targetUrl = ExtractQueryParam(reqPath, "url");
      int contentLen = 0;
      var mLen = Regex.Match(reqHeader ?? "", @"^Content-Length:\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
      if (mLen.Success) int.TryParse(mLen.Groups[1].Value, out contentLen);
      if (contentLen > 0 && contentLen <= 4096) {
        try {
          byte[] bodyBytes = ReadExact(stream, contentLen);
          string bodyStr = Encoding.UTF8.GetString(bodyBytes);
          if (string.IsNullOrWhiteSpace(targetUrl)) targetUrl = ExtractJsonString(bodyStr, "url");
        } catch { }
      }
      targetUrl = (targetUrl ?? "").Trim();
      if (!targetUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
          !targetUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
        WriteSimpleResponse(stream, "400 Bad Request", "application/json", "{\"ok\":false,\"error\":\"Invalid URL\"}");
        return;
      }
      WriteSimpleResponse(stream, "200 OK", "application/json", string.Format("{{\"ok\":true,\"url\":\"{0}\"}}", EscapeJson(targetUrl)));
      if (UrlUploaded != null) UrlUploaded(targetUrl);
    }

    void HandlePairRequest(NetworkStream stream, string firstLine, string reqHeader) {
      var mPath = Regex.Match(firstLine, @"(?:GET|POST)\s+([^\s]+)");
      string reqPath = mPath.Success ? mPath.Groups[1].Value : "/pair-request";
      string reqId = ExtractQueryParam(reqPath, "id");
      string deviceName = ExtractQueryParam(reqPath, "device");

      int contentLen = 0;
      var mLen = Regex.Match(reqHeader ?? "", @"^Content-Length:\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
      if (mLen.Success) int.TryParse(mLen.Groups[1].Value, out contentLen);
      if (contentLen > 0 && contentLen <= 4096) {
        try {
          byte[] bodyBytes = ReadExact(stream, contentLen);
          string bodyStr = Encoding.UTF8.GetString(bodyBytes);
          if (string.IsNullOrWhiteSpace(reqId)) reqId = ExtractJsonString(bodyStr, "requestId");
          if (string.IsNullOrWhiteSpace(reqId)) reqId = ExtractJsonString(bodyStr, "id");
          if (string.IsNullOrWhiteSpace(deviceName)) deviceName = ExtractJsonString(bodyStr, "deviceName");
        } catch { }
      }

      if (string.IsNullOrWhiteSpace(reqId)) reqId = Guid.NewGuid().ToString("N").Substring(0, 12);
      if (string.IsNullOrWhiteSpace(deviceName)) deviceName = "iPhone";

      bool isNew = false;
      lock (pairLock) {
        var now = DateTime.UtcNow;
        var expired = new List<string>();
        foreach (var kv in pairRequests) {
          if ((now - kv.Value.CreatedUtc).TotalMinutes > 2) expired.Add(kv.Key);
        }
        foreach (var k in expired) pairRequests.Remove(k);

        if (!pairRequests.ContainsKey(reqId)) {
          pairRequests[reqId] = new PairRequestEntry {
            Id = reqId,
            DeviceName = deviceName,
            Status = "pending",
            CreatedUtc = now
          };
          isNew = true;
        }
      }

      string resp = string.Format("{{\"ok\":true,\"id\":\"{0}\",\"status\":\"pending\"}}", EscapeJson(reqId));
      WriteSimpleResponse(stream, "200 OK", "application/json", resp);
      if (isNew && PairRequested != null) {
        ThreadPool.QueueUserWorkItem(_ => PairRequested(reqId, deviceName));
      }
    }

    void HandlePairStatus(NetworkStream stream, string firstLine) {
      var mPath = Regex.Match(firstLine, @"GET\s+([^\s]+)");
      string reqPath = mPath.Success ? mPath.Groups[1].Value : "/pair-status";
      string reqId = ExtractQueryParam(reqPath, "id");
      PairRequestEntry entry = null;
      if (!string.IsNullOrEmpty(reqId)) {
        lock (pairLock) { pairRequests.TryGetValue(reqId, out entry); }
      }
      if (entry == null || (DateTime.UtcNow - entry.CreatedUtc).TotalMinutes > 2) {
        WriteSimpleResponse(stream, "404 Not Found", "application/json", "{\"status\":\"expired\"}");
        return;
      }
      if (entry.Status == "approved") {
        string hostName = Environment.MachineName ?? "Windows PC";
        string ok = string.Format(
          "{{\"status\":\"approved\",\"token\":\"{0}\",\"hostName\":\"{1}\",\"port\":{2}}}",
          EscapeJson(token ?? ""),
          EscapeJson(hostName),
          port
        );
        WriteSimpleResponse(stream, "200 OK", "application/json", ok);
        return;
      }
      WriteSimpleResponse(stream, "200 OK", "application/json", string.Format("{{\"status\":\"{0}\"}}", EscapeJson(entry.Status)));
    }

    static string ExtractJsonString(string json, string key) {
      if (string.IsNullOrEmpty(json)) return null;
      var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
      return m.Success ? m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\\\", "\\") : null;
    }

    static string SanitizeFileName(string raw) {
      string name = string.IsNullOrWhiteSpace(raw) ? "" : raw.Trim();
      if (!string.IsNullOrEmpty(name)) {
        name = name.Replace('/', '_').Replace('\\', '_');
        name = Path.GetFileName(name);
        foreach (char c in Path.GetInvalidFileNameChars()) {
          name = name.Replace(c, '_');
        }
        name = name.Trim();
      }
      if (string.IsNullOrEmpty(name) || name == "." || name == "..") {
        name = "engawa_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bin";
      }
      return name;
    }

    static string GetUniqueFilePath(string dir, string fileName) {
      string candidate = Path.Combine(dir, fileName);
      if (!File.Exists(candidate)) return candidate;
      string stem = Path.GetFileNameWithoutExtension(fileName);
      string ext = Path.GetExtension(fileName);
      for (int i = 1; i <= 9999; i++) {
        string next = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, i, ext));
        if (!File.Exists(next)) return next;
      }
      return Path.Combine(dir, Guid.NewGuid().ToString("N").Substring(0, 6) + "_" + fileName);
    }

    static void WriteSimpleResponse(NetworkStream stream, string status, string contentType, string text) {
      byte[] body = Encoding.UTF8.GetBytes(text ?? "");
      string hdr = "HTTP/1.1 " + status + "\r\nContent-Type: " + contentType + "; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
      byte[] hb = Encoding.ASCII.GetBytes(hdr);
      stream.Write(hb, 0, hb.Length);
      stream.Write(body, 0, body.Length);
    }

    static string ExtractQueryParam(string path, string key) {
      if (string.IsNullOrEmpty(path)) return null;
      int q = path.IndexOf('?');
      if (q < 0) return null;
      string query = path.Substring(q + 1);
      string[] pairs = query.Split('&');
      for (int i = 0; i < pairs.Length; i++) {
        int eq = pairs[i].IndexOf('=');
        if (eq <= 0) continue;
        string k = pairs[i].Substring(0, eq);
        if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) {
          try { return Uri.UnescapeDataString(pairs[i].Substring(eq + 1)); }
          catch { return pairs[i].Substring(eq + 1); }
        }
      }
      return null;
    }

    static string ReadHttpHeader(NetworkStream stream) {
      var ms = new MemoryStream();
      byte[] buf = new byte[1];
      int crlfCount = 0;
      while (ms.Length < 16384) {
        int r = stream.Read(buf, 0, 1);
        if (r <= 0) return null;
        ms.WriteByte(buf[0]);
        byte[] arr = ms.GetBuffer();
        int len = (int)ms.Length;
        if (len >= 4 && arr[len - 4] == 13 && arr[len - 3] == 10 && arr[len - 2] == 13 && arr[len - 1] == 10) {
          return Encoding.ASCII.GetString(arr, 0, len);
        }
        crlfCount++;
      }
      return null;
    }

    void ReadWsFrames(ClientConn conn) {
      while (running && conn.Alive) {
        int b1 = conn.Stream.ReadByte();
        if (b1 < 0) break;
        int b2 = conn.Stream.ReadByte();
        if (b2 < 0) break;

        int opcode = b1 & 0x0F;
        bool masked = (b2 & 0x80) != 0;
        long payloadLen = b2 & 0x7F;
        if (payloadLen == 126) {
          byte[] ext = ReadExact(conn.Stream, 2);
          payloadLen = (ext[0] << 8) | ext[1];
        } else if (payloadLen == 127) {
          byte[] ext = ReadExact(conn.Stream, 8);
          payloadLen = 0;
          for (int i = 0; i < 8; i++) payloadLen = (payloadLen << 8) | ext[i];
        }
        if (payloadLen > 2 * 1024 * 1024) break;

        byte[] maskKey = masked ? ReadExact(conn.Stream, 4) : null;
        byte[] payload = ReadExact(conn.Stream, (int)payloadLen);
        if (masked && maskKey != null) {
          for (int i = 0; i < payload.Length; i++) payload[i] ^= maskKey[i % 4];
        }

        if (opcode == 0x8) break; // Close
        if (opcode == 0x9) { SendFrame(conn, 0xA, payload); continue; } // Pong
        if (opcode == 0x1 || opcode == 0x0) {
          string msg = Encoding.UTF8.GetString(payload);
          ProcessMessage(msg);
        }
      }
    }

    static byte[] ReadExact(NetworkStream stream, int count) {
      byte[] buf = new byte[count];
      int off = 0;
      while (off < count) {
        int r = stream.Read(buf, off, count - off);
        if (r <= 0) throw new EndOfStreamException();
        off += r;
      }
      return buf;
    }

    void ProcessMessage(string json) {
      string type = ReadJsonStr(json, "type");
      if (type == "update") {
        string sid = ReadJsonStr(json, "sessionId");
        string text = ReadJsonStr(json, "text");
        if (TextReceived != null) TextReceived(sid, text);
      } else if (type == "key") {
        string key = ReadJsonStr(json, "key");
        if (KeyActionReceived != null) KeyActionReceived(key);
      } else if (type == "register_apns") {
        string dev = ReadJsonStr(json, "deviceToken");
        string act = ReadJsonStr(json, "activityToken");
        bool? sandbox = ReadJsonBoolNullable(json, "sandbox");
        if (ApnsTokenReceived != null) ApnsTokenReceived(dev, act, sandbox);
      } else if (type == "media") {
        string action = ReadJsonStr(json, "action");
        double pos = ReadJsonDouble(json, "position", 0.0);
        if (MediaActionReceived != null) MediaActionReceived(action, pos);
      } else if (type == "gamepad") {
        string action = ReadJsonStr(json, "action");
        if (action == "disconnect" || action == "reset") {
          if (GamepadDisconnectReceived != null) GamepadDisconnectReceived();
        } else {
          string mode = ReadJsonStr(json, "mode");
          ushort btns = (ushort)Math.Max(0, Math.Min(65535, (int)Math.Round(ReadJsonDouble(json, "buttons", 0.0))));
          double lx = ReadJsonDouble(json, "lx", 0.0);
          double ly = ReadJsonDouble(json, "ly", 0.0);
          double rx = ReadJsonDouble(json, "rx", 0.0);
          double ry = ReadJsonDouble(json, "ry", 0.0);
          double lt = ReadJsonDouble(json, "lt", 0.0);
          double rt = ReadJsonDouble(json, "rt", 0.0);
          if (GamepadStateReceived != null) GamepadStateReceived(mode, btns, lx, ly, rx, ry, lt, rt);
        }
      } else if (type == "mouse") {
        string action = ReadJsonStr(json, "action");
        int dx = (int)Math.Round(ReadJsonDouble(json, "dx", 0.0));
        int dy = (int)Math.Round(ReadJsonDouble(json, "dy", 0.0));
        if (MouseActionReceived != null) MouseActionReceived(action, dx, dy);
      }
    }

    public void BroadcastFocus(FocusFieldInfo info) {
      string json = string.Format(
        "{{\"type\":\"focus\",\"sessionId\":\"{0}\",\"isEditable\":{1},\"appName\":\"{2}\",\"fieldName\":\"{3}\",\"text\":\"{4}\"}}",
        EscapeJson(info.SessionId),
        info.IsEditable ? "true" : "false",
        EscapeJson(info.AppName),
        EscapeJson(info.FieldName),
        EscapeJson(info.Text)
      );
      BroadcastText(json);
    }

    public void BroadcastClipboard(IList<string> items) {
      var sb = new StringBuilder();
      sb.Append("{\"type\":\"clipboard\",\"latest\":\"");
      sb.Append(items != null && items.Count > 0 ? EscapeJson(items[0]) : "");
      sb.Append("\",\"items\":[");
      if (items != null) {
        for (int i = 0; i < items.Count; i++) {
          if (i > 0) sb.Append(",");
          sb.Append("\"").Append(EscapeJson(items[i])).Append("\"");
        }
      }
      sb.Append("]}");
      BroadcastText(sb.ToString());
    }

    public void BroadcastClipboardImage(string base64DataUrl, int width, int height, string fullUrl = "") {
      if (string.IsNullOrEmpty(base64DataUrl)) return;
      string urlPart = string.IsNullOrEmpty(fullUrl) ? "" : string.Format(",\"url\":\"{0}\"", EscapeJson(fullUrl));
      string json = string.Format(
        "{{\"type\":\"clipboard_image\",\"width\":{0},\"height\":{1},\"image\":\"{2}\"{3}}}",
        width,
        height,
        EscapeJson(base64DataUrl),
        urlPart
      );
      BroadcastText(json);
    }

    public void BroadcastShareFile(SharedFileEntry entry, string lanIp, int serverPort) {
      if (entry == null) return;
      string url = string.Format("http://{0}:{1}/file?id={2}&token={3}", lanIp, serverPort, Uri.EscapeDataString(entry.Id), Uri.EscapeDataString(token ?? ""));
      string json = string.Format(
        "{{\"type\":\"share\",\"kind\":\"file\",\"id\":\"{0}\",\"name\":\"{1}\",\"size\":{2},\"url\":\"{3}\"}}",
        EscapeJson(entry.Id),
        EscapeJson(entry.FileName),
        entry.Size,
        EscapeJson(url)
      );
      BroadcastText(json);
    }

    public void BroadcastShareUrl(string url, string title) {
      if (string.IsNullOrEmpty(url)) return;
      string json = string.Format(
        "{{\"type\":\"share\",\"kind\":\"url\",\"title\":\"{0}\",\"url\":\"{1}\"}}",
        EscapeJson(title ?? ""),
        EscapeJson(url)
      );
      BroadcastText(json);
    }

    public void BroadcastMedia(MediaStateInfo m) {
      if (m == null) return;
      string json = string.Format(
        "{{\"type\":\"media\",\"hasSession\":{0},\"app\":\"{1}\",\"title\":\"{2}\",\"artist\":\"{3}\",\"album\":\"{4}\",\"isPlaying\":{5},\"position\":{6},\"duration\":{7},\"thumb\":\"{8}\"}}",
        m.HasSession ? "true" : "false",
        EscapeJson(m.AppId),
        EscapeJson(m.Title),
        EscapeJson(m.Artist),
        EscapeJson(m.Album),
        m.IsPlaying ? "true" : "false",
        m.PositionSec.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
        m.DurationSec.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
        EscapeJson(m.ThumbBase64)
      );
      BroadcastText(json);
    }

    public void BroadcastText(string text) {
      byte[] data = Encoding.UTF8.GetBytes(text);
      List<ClientConn> snapshot;
      lock (clientsLock) snapshot = new List<ClientConn>(clients);
      foreach (var c in snapshot) {
        if (!c.Alive) continue;
        try { SendFrame(c, 0x1, data); } catch { c.Alive = false; }
      }
    }

    static void SendFrame(ClientConn conn, int opcode, byte[] data) {
      lock (conn.SendLock) {
        using (var ms = new MemoryStream()) {
          ms.WriteByte((byte)(0x80 | opcode));
          if (data.Length < 126) {
            ms.WriteByte((byte)data.Length);
          } else if (data.Length <= 65535) {
            ms.WriteByte(126);
            ms.WriteByte((byte)(data.Length >> 8));
            ms.WriteByte((byte)(data.Length & 0xFF));
          } else {
            ms.WriteByte(127);
            long len = data.Length;
            for (int i = 7; i >= 0; i--) ms.WriteByte((byte)((len >> (8 * i)) & 0xFF));
          }
          ms.Write(data, 0, data.Length);
          byte[] frame = ms.ToArray();
          conn.Stream.Write(frame, 0, frame.Length);
        }
      }
    }

    static bool? ReadJsonBoolNullable(string json, string key) {
      var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
      if (!m.Success) return null;
      return string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
    }

    static string ReadJsonStr(string json, string key) {
      var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
      if (!m.Success) return "";
      return UnescapeJson(m.Groups[1].Value);
    }

    public static string EscapeJson(string s) {
      if (string.IsNullOrEmpty(s)) return "";
      var sb = new StringBuilder(s.Length);
      foreach (char c in s) {
        if (c == '\\') sb.Append("\\\\");
        else if (c == '"') sb.Append("\\\"");
        else if (c == '\r') sb.Append("\\r");
        else if (c == '\n') sb.Append("\\n");
        else if (c == '\t') sb.Append("\\t");
        else if (c < 32) sb.AppendFormat("\\u{0:x4}", (int)c);
        else sb.Append(c);
      }
      return sb.ToString();
    }

    static double ReadJsonDouble(string json, string key, double fallback) {
      var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
      double v;
      if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
      return fallback;
    }

    static string UnescapeJson(string s) {
      if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s;
      var sb = new StringBuilder(s.Length);
      for (int i = 0; i < s.Length; i++) {
        char c = s[i];
        if (c == '\\' && i + 1 < s.Length) {
          char n = s[++i];
          if (n == 'n') sb.Append('\n');
          else if (n == 'r') sb.Append('\r');
          else if (n == 't') sb.Append('\t');
          else if (n == '"' || n == '\\' || n == '/') sb.Append(n);
          else if (n == 'u' && i + 4 < s.Length) {
            int code;
            if (int.TryParse(s.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code)) {
              sb.Append((char)code);
              i += 4;
            }
          } else sb.Append(n);
        } else sb.Append(c);
      }
      return sb.ToString();
    }

    public void Dispose() {
      running = false;
      try { if (listener != null) listener.Stop(); } catch { }
      lock (clientsLock) {
        foreach (var c in clients) {
          c.Alive = false;
          try { c.Tcp.Close(); } catch { }
        }
        clients.Clear();
      }
    }
  }
}
