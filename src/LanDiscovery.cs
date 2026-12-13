using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace RemoteInputBridge {
  /// <summary>
  /// Dual-layer LAN discovery responder:
  /// 1) Standard Bonjour / mDNS (_remoteinput._tcp.local. on 224.0.0.251:5353)
  ///    for zero-entitlement iOS NWBrowser discovery.
  /// 2) Lightweight UDP responder on port 19846 ("RIB_DISCOVER_V1") as unicast/LAN fallback.
  /// Never exposes pairingToken.
  /// </summary>
  public sealed class LanDiscoveryResponder : IDisposable {
    public const int DiscoveryPort = 19846;
    const int MdnsPort = 5353;
    const string MdnsGroup = "224.0.0.251";
    const string ProbeMagic = "RIB_DISCOVER_V1";

    readonly Func<string> ipProvider;
    readonly int wsPort;
    readonly Func<string> tokenProvider;

    public event Action<string, int, int> UdpMouseReceived;
    public event Action<string, ushort, double, double, double, double, double, double> UdpGamepadReceived;

    UdpClient udp;
    Thread udpThread;

    UdpClient mdns;
    Thread mdnsThread;
    IPEndPoint mdnsEndPoint;

    volatile bool running;

    public LanDiscoveryResponder(Func<string> ipProvider, int wsPort, Func<string> tokenProvider = null) {
      this.ipProvider = ipProvider;
      this.wsPort = wsPort;
      this.tokenProvider = tokenProvider;
      this.mdnsEndPoint = new IPEndPoint(IPAddress.Parse(MdnsGroup), MdnsPort);
    }

    public void Start() {
      if (running) return;
      running = true;
      StartUdpFallback();
      StartMdnsResponder();
    }

    void StartUdpFallback() {
      try {
        udp = new UdpClient();
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
        udp.EnableBroadcast = true;
        udpThread = new Thread(UdpListenLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        udpThread.Start();
      } catch {
        try { if (udp != null) udp.Close(); } catch { }
        udp = null;
      }
    }

    void UdpListenLoop() {
      var remote = new IPEndPoint(IPAddress.Any, 0);
      while (running && udp != null) {
        try {
          byte[] data = udp.Receive(ref remote);
          if (data == null || data.Length == 0) continue;
          string msg = Encoding.UTF8.GetString(data).Trim();
          if (msg.StartsWith("RIBM|", StringComparison.Ordinal)) {
            HandleUdpMouse(msg);
            continue;
          }
          if (msg.StartsWith("RIBG|", StringComparison.Ordinal)) {
            HandleUdpGamepad(msg);
            continue;
          }
          if (!string.Equals(msg, ProbeMagic, StringComparison.Ordinal)) continue;

          string ip = GetCurrentIp();
          string hostName = Environment.MachineName ?? "Windows PC";
          string reply = string.Format(
            "{{\"type\":\"discover_reply\",\"name\":\"{0}\",\"ip\":\"{1}\",\"port\":{2}}}",
            WsServer.EscapeJson(hostName),
            WsServer.EscapeJson(ip),
            wsPort
          );
          byte[] replyBytes = Encoding.UTF8.GetBytes(reply);
          udp.Send(replyBytes, replyBytes.Length, remote);
        } catch {
          if (!running) break;
        }
      }
    }

    void HandleUdpMouse(string msg) {
      if (UdpMouseReceived == null || tokenProvider == null) return;
      string[] parts = msg.Split('|');
      if (parts.Length < 5) return;
      string expected = tokenProvider();
      if (!string.IsNullOrEmpty(expected) && !string.Equals(parts[1], expected, StringComparison.Ordinal)) return;
      int dx = 0, dy = 0;
      int.TryParse(parts[3], out dx);
      int.TryParse(parts[4], out dy);
      UdpMouseReceived(parts[2], dx, dy);
    }

    void HandleUdpGamepad(string msg) {
      if (UdpGamepadReceived == null || tokenProvider == null) return;
      string[] parts = msg.Split('|');
      if (parts.Length < 10) return;
      string expected = tokenProvider();
      if (!string.IsNullOrEmpty(expected) && !string.Equals(parts[1], expected, StringComparison.Ordinal)) return;
      ushort btns = 0;
      double lx = 0, ly = 0, rx = 0, ry = 0, lt = 0, rt = 0;
      ushort.TryParse(parts[3], out btns);
      double.TryParse(parts[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lx);
      double.TryParse(parts[5], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ly);
      double.TryParse(parts[6], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rx);
      double.TryParse(parts[7], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ry);
      double.TryParse(parts[8], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lt);
      double.TryParse(parts[9], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rt);
      UdpGamepadReceived(parts[2], btns, lx, ly, rx, ry, lt, rt);
    }

    void StartMdnsResponder() {
      try {
        mdns = new UdpClient();
        mdns.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        mdns.Client.Bind(new IPEndPoint(IPAddress.Any, MdnsPort));
        mdns.JoinMulticastGroup(IPAddress.Parse(MdnsGroup));
        mdns.MulticastLoopback = true;

        mdnsThread = new Thread(MdnsListenLoop) { IsBackground = true };
        mdnsThread.Start();

        // Send initial Bonjour announcement so listening iOS devices see us immediately
        SendMdnsAnnouncement(120);
      } catch {
        try { if (mdns != null) mdns.Close(); } catch { }
        mdns = null;
      }
    }

    void MdnsListenLoop() {
      var remote = new IPEndPoint(IPAddress.Any, 0);
      byte[] serviceNeedle = Encoding.ASCII.GetBytes("\x0c_remoteinput\x04_tcp\x05local");
      byte[] browseNeedle = Encoding.ASCII.GetBytes("\x09_services\x07_dns-sd\x04_udp\x05local");

      while (running && mdns != null) {
        try {
          byte[] data = mdns.Receive(ref remote);
          if (data == null || data.Length < 12) continue;

          // Only answer DNS queries (QR bit == 0)
          if ((data[2] & 0x80) != 0) continue;

          bool matchesService = ContainsAsciiIgnoreCase(data, serviceNeedle);
          bool matchesBrowse = !matchesService && ContainsAsciiIgnoreCase(data, browseNeedle);
          if (!matchesService && !matchesBrowse) continue;

          byte[] resp = BuildMdnsResponsePacket(120, includeBrowsePtr: matchesBrowse);
          if (resp == null || resp.Length == 0) continue;

          mdns.Send(resp, resp.Length, mdnsEndPoint);
          if (remote.Port != MdnsPort) {
            try { mdns.Send(resp, resp.Length, remote); } catch { }
          }
        } catch {
          if (!running) break;
        }
      }
    }

    public void SendMdnsAnnouncement(uint ttlSeconds) {
      if (mdns == null) return;
      try {
        byte[] packet = BuildMdnsResponsePacket(ttlSeconds, includeBrowsePtr: false);
        if (packet != null && packet.Length > 0) {
          mdns.Send(packet, packet.Length, mdnsEndPoint);
        }
      } catch { }
    }

    string GetCurrentIp() {
      try {
        string ip = ipProvider != null ? ipProvider() : null;
        if (!string.IsNullOrEmpty(ip)) return ip;
      } catch { }
      return "127.0.0.1";
    }

    byte[] BuildMdnsResponsePacket(uint ttl, bool includeBrowsePtr) {
      string ipStr = GetCurrentIp();
      IPAddress ipAddr;
      if (!IPAddress.TryParse(ipStr, out ipAddr)) return null;
      byte[] ipBytes = ipAddr.GetAddressBytes();
      if (ipBytes == null || ipBytes.Length != 4) return null;

      string rawName = Environment.MachineName;
      if (string.IsNullOrEmpty(rawName)) rawName = "Windows-PC";
      string instanceLabel = SanitizeInstanceLabel(rawName);
      string hostLabel = SanitizeHostLabel(rawName);

      byte[] browseName = EncodeDnsName("_services", "_dns-sd", "_udp", "local");
      byte[] serviceType = EncodeDnsName("_remoteinput", "_tcp", "local");
      byte[] instanceName = EncodeDnsName(instanceLabel, "_remoteinput", "_tcp", "local");
      byte[] hostTarget = EncodeDnsName(hostLabel, "local");

      var buf = new List<byte>(512);
      int answerCount = includeBrowsePtr ? 5 : 4;

      // DNS Header (12 bytes): ID=0, Flags=0x8400 (Response + Authoritative)
      WriteUInt16(buf, 0x0000);
      WriteUInt16(buf, 0x8400);
      WriteUInt16(buf, 0x0000); // QDCOUNT
      WriteUInt16(buf, (ushort)answerCount); // ANCOUNT
      WriteUInt16(buf, 0x0000); // NSCOUNT
      WriteUInt16(buf, 0x0000); // ARCOUNT

      if (includeBrowsePtr) {
        // PTR: _services._dns-sd._udp.local. -> _remoteinput._tcp.local.
        WriteResourceRecord(buf, browseName, 12, 0x0001, ttl, serviceType);
      }

      // 1. PTR: _remoteinput._tcp.local. -> <instance>._remoteinput._tcp.local.
      WriteResourceRecord(buf, serviceType, 12, 0x0001, ttl, instanceName);

      // 2. SRV: <instance>._remoteinput._tcp.local. -> priority 0, weight 0, port, <host>.local.
      var srvData = new List<byte>(6 + hostTarget.Length);
      WriteUInt16(srvData, 0);
      WriteUInt16(srvData, 0);
      WriteUInt16(srvData, (ushort)wsPort);
      srvData.AddRange(hostTarget);
      WriteResourceRecord(buf, instanceName, 33, 0x8001, ttl, srvData.ToArray());

      // 3. TXT: v=1, ip=<ip>, port=<wsPort>, name=<rawName>
      byte[] txtData = EncodeTxtStrings(new string[] {
        "v=1",
        "ip=" + ipStr,
        "port=" + wsPort,
        "name=" + instanceLabel
      });
      WriteResourceRecord(buf, instanceName, 16, 0x8001, ttl, txtData);

      // 4. A: <host>.local. -> IPv4
      WriteResourceRecord(buf, hostTarget, 1, 0x8001, ttl, ipBytes);

      return buf.ToArray();
    }

    static void WriteResourceRecord(List<byte> buf, byte[] name, ushort type, ushort rrClass, uint ttl, byte[] rdata) {
      buf.AddRange(name);
      WriteUInt16(buf, type);
      WriteUInt16(buf, rrClass);
      WriteUInt32(buf, ttl);
      WriteUInt16(buf, (ushort)rdata.Length);
      buf.AddRange(rdata);
    }

    static byte[] EncodeDnsName(params string[] labels) {
      var list = new List<byte>(64);
      for (int i = 0; i < labels.Length; i++) {
        byte[] bytes = Encoding.UTF8.GetBytes(labels[i]);
        int len = Math.Min(bytes.Length, 63);
        list.Add((byte)len);
        for (int j = 0; j < len; j++) list.Add(bytes[j]);
      }
      list.Add(0);
      return list.ToArray();
    }

    static byte[] EncodeTxtStrings(string[] entries) {
      var list = new List<byte>(128);
      for (int i = 0; i < entries.Length; i++) {
        byte[] bytes = Encoding.UTF8.GetBytes(entries[i]);
        int len = Math.Min(bytes.Length, 255);
        list.Add((byte)len);
        for (int j = 0; j < len; j++) list.Add(bytes[j]);
      }
      if (list.Count == 0) list.Add(0);
      return list.ToArray();
    }

    static string SanitizeInstanceLabel(string input) {
      string cleaned = (input ?? "Windows-PC").Replace(".", "-").Trim();
      if (cleaned.Length == 0) cleaned = "Windows-PC";
      if (cleaned.Length > 48) cleaned = cleaned.Substring(0, 48);
      return cleaned;
    }

    static string SanitizeHostLabel(string input) {
      var sb = new StringBuilder();
      string src = (input ?? "windows-pc").ToLowerInvariant();
      for (int i = 0; i < src.Length && sb.Length < 48; i++) {
        char c = src[i];
        if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-') {
          sb.Append(c);
        } else if (c == '_' || c == ' ') {
          sb.Append('-');
        }
      }
      string res = sb.ToString().Trim('-');
      return res.Length > 0 ? res : "windows-pc";
    }

    static void WriteUInt16(List<byte> buf, ushort val) {
      buf.Add((byte)((val >> 8) & 0xFF));
      buf.Add((byte)(val & 0xFF));
    }

    static void WriteUInt32(List<byte> buf, uint val) {
      buf.Add((byte)((val >> 24) & 0xFF));
      buf.Add((byte)((val >> 16) & 0xFF));
      buf.Add((byte)((val >> 8) & 0xFF));
      buf.Add((byte)(val & 0xFF));
    }

    static bool ContainsAsciiIgnoreCase(byte[] haystack, byte[] needle) {
      if (haystack == null || needle == null || needle.Length == 0 || haystack.Length < needle.Length) return false;
      int limit = haystack.Length - needle.Length;
      for (int i = 0; i <= limit; i++) {
        bool match = true;
        for (int j = 0; j < needle.Length; j++) {
          byte a = haystack[i + j];
          byte b = needle[j];
          if (a >= 'A' && a <= 'Z') a = (byte)(a + 32);
          if (b >= 'A' && b <= 'Z') b = (byte)(b + 32);
          if (a != b) { match = false; break; }
        }
        if (match) return true;
      }
      return false;
    }

    public void Dispose() {
      running = false;
      SendMdnsAnnouncement(0); // Bonjour goodbye packet
      try { if (udp != null) udp.Close(); } catch { }
      try { if (mdns != null) mdns.Close(); } catch { }
    }
  }
}
