using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace RemoteInputBridge {
  public static class QrEncoder {
    // Version 1..5, ECC-L data codewords, ecc codewords per block (all 1 block for V1..V5 ECC-L)
    static readonly int[] DataCodewords = { 0, 19, 34, 55, 80, 108 };
    static readonly int[] EccCodewords = { 0, 7, 10, 15, 20, 26 };
    static readonly int[][] AlignPos = {
      null,
      new int[0],
      new[] { 6, 18 },
      new[] { 6, 22 },
      new[] { 6, 26 },
      new[] { 6, 30 }
    };

    public static bool[,] Encode(string text) {
      byte[] raw = Encoding.UTF8.GetBytes(text);
      int ver = 1;
      while (ver <= 5 && (raw.Length + 2) > DataCodewords[ver]) ver++;
      if (ver > 5) ver = 5;

      int dataLen = DataCodewords[ver];
      int eccLen = EccCodewords[ver];
      var bits = new List<int>();
      AddBits(bits, 0x4, 4); // Byte mode
      AddBits(bits, Math.Min(raw.Length, dataLen - 2), 8);
      for (int i = 0; i < raw.Length && bits.Count + 8 <= dataLen * 8; i++) AddBits(bits, raw[i], 8);
      int term = Math.Min(4, dataLen * 8 - bits.Count);
      AddBits(bits, 0, term);
      while (bits.Count % 8 != 0) bits.Add(0);
      int padIdx = 0;
      while (bits.Count < dataLen * 8) { AddBits(bits, (padIdx++ % 2 == 0) ? 0xEC : 0x11, 8); }

      byte[] data = new byte[dataLen];
      for (int i = 0; i < dataLen; i++) {
        int b = 0;
        for (int j = 0; j < 8; j++) b = (b << 1) | bits[i * 8 + j];
        data[i] = (byte)b;
      }

      byte[] ecc = ComputeEcc(data, eccLen);
      byte[] all = new byte[dataLen + eccLen];
      Array.Copy(data, 0, all, 0, dataLen);
      Array.Copy(ecc, 0, all, dataLen, eccLen);

      int size = ver * 4 + 17;
      bool[,] modules = new bool[size, size];
      bool[,] isFunc = new bool[size, size];

      DrawFinder(modules, isFunc, 0, 0);
      DrawFinder(modules, isFunc, size - 7, 0);
      DrawFinder(modules, isFunc, 0, size - 7);
      foreach (int r in AlignPos[ver]) {
        foreach (int c in AlignPos[ver]) {
          if (isFunc[r, c]) continue;
          DrawAlign(modules, isFunc, r, c);
        }
      }
      for (int i = 8; i < size - 8; i++) {
        modules[6, i] = modules[i, 6] = (i % 2 == 0);
        isFunc[6, i] = isFunc[i, 6] = true;
      }
      modules[size - 8, 8] = true;
      isFunc[size - 8, 8] = true;
      ReserveFormat(isFunc, size);

      PlaceData(modules, isFunc, all, size);

      int bestMask = 0, bestPenalty = int.MaxValue;
      for (int m = 0; m < 8; m++) {
        bool[,] cand = (bool[,])modules.Clone();
        ApplyMask(cand, isFunc, m, size);
        DrawFormat(cand, m, size);
        int pen = Penalty(cand, size);
        if (pen < bestPenalty) { bestPenalty = pen; bestMask = m; }
      }
      ApplyMask(modules, isFunc, bestMask, size);
      DrawFormat(modules, bestMask, size);
      return modules;
    }

    public static Bitmap RenderBitmap(string text, int scale, int quiet) {
      bool[,] m = Encode(text);
      int n = m.GetLength(0);
      int px = (n + quiet * 2) * scale;
      var bmp = new Bitmap(px, px);
      using (var g = Graphics.FromImage(bmp)) {
        g.Clear(Color.White);
        using (var b = new SolidBrush(Color.FromArgb(18, 18, 22))) {
          for (int r = 0; r < n; r++) {
            for (int c = 0; c < n; c++) {
              if (m[r, c]) g.FillRectangle(b, (c + quiet) * scale, (r + quiet) * scale, scale, scale);
            }
          }
        }
      }
      return bmp;
    }

    static void AddBits(List<int> bits, int val, int count) {
      for (int i = count - 1; i >= 0; i--) bits.Add((val >> i) & 1);
    }

    static void DrawFinder(bool[,] m, bool[,] f, int r, int c) {
      for (int dr = -1; dr <= 7; dr++) {
        for (int dc = -1; dc <= 7; dc++) {
          int rr = r + dr, cc = c + dc;
          if (rr < 0 || cc < 0 || rr >= m.GetLength(0) || cc >= m.GetLength(0)) continue;
          bool dark = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6 &&
            (dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
          m[rr, cc] = dark;
          f[rr, cc] = true;
        }
      }
    }

    static void DrawAlign(bool[,] m, bool[,] f, int r, int c) {
      for (int dr = -2; dr <= 2; dr++) {
        for (int dc = -2; dc <= 2; dc++) {
          m[r + dr, c + dc] = Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1;
          f[r + dr, c + dc] = true;
        }
      }
    }

    static void ReserveFormat(bool[,] f, int s) {
      for (int i = 0; i <= 8; i++) { f[8, i] = f[i, 8] = true; }
      for (int i = 0; i < 8; i++) { f[8, s - 1 - i] = f[s - 1 - i, 8] = true; }
    }

    static void PlaceData(bool[,] m, bool[,] f, byte[] data, int s) {
      int bitIdx = 0, totalBits = data.Length * 8;
      bool up = true;
      for (int col = s - 1; col >= 1; col -= 2) {
        if (col == 6) col = 5;
        for (int step = 0; step < s; step++) {
          int r = up ? (s - 1 - step) : step;
          for (int dc = 0; dc < 2; dc++) {
            int c = col - dc;
            if (f[r, c]) continue;
            bool bit = false;
            if (bitIdx < totalBits) bit = ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
            m[r, c] = bit;
            bitIdx++;
          }
        }
        up = !up;
      }
    }

    static void ApplyMask(bool[,] m, bool[,] f, int mask, int s) {
      for (int r = 0; r < s; r++) {
        for (int c = 0; c < s; c++) {
          if (f[r, c]) continue;
          bool inv = false;
          switch (mask) {
            case 0: inv = (r + c) % 2 == 0; break;
            case 1: inv = r % 2 == 0; break;
            case 2: inv = c % 3 == 0; break;
            case 3: inv = (r + c) % 3 == 0; break;
            case 4: inv = (r / 2 + c / 3) % 2 == 0; break;
            case 5: inv = (r * c) % 2 + (r * c) % 3 == 0; break;
            case 6: inv = ((r * c) % 2 + (r * c) % 3) % 2 == 0; break;
            case 7: inv = ((r + c) % 2 + (r * c) % 3) % 2 == 0; break;
          }
          if (inv) m[r, c] = !m[r, c];
        }
      }
    }

    static void DrawFormat(bool[,] m, int mask, int s) {
      int data = (1 << 3) | mask; // ECC-L = 01
      int rem = data;
      for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
      int bits = ((data << 10) | rem) ^ 0x5412;

      // Top-left copy: MSB (bit 14) at (8,0) -> LSB (bit 0) at (0,8)
      for (int i = 0; i <= 5; i++) m[8, i] = ((bits >> (14 - i)) & 1) != 0;
      m[8, 7] = ((bits >> 8) & 1) != 0;
      m[8, 8] = ((bits >> 7) & 1) != 0;
      m[7, 8] = ((bits >> 6) & 1) != 0;
      for (int i = 0; i <= 5; i++) m[5 - i, 8] = ((bits >> (5 - i)) & 1) != 0;

      // Bottom-left copy: bit 14 at (s-1, 8) .. bit 8 at (s-7, 8), preserving dark module at (s-8, 8)
      for (int i = 0; i < 7; i++) m[s - 1 - i, 8] = ((bits >> (14 - i)) & 1) != 0;

      // Top-right copy: bit 7 at (8, s-8) .. bit 0 at (8, s-1)
      for (int i = 0; i < 8; i++) m[8, s - 8 + i] = ((bits >> (7 - i)) & 1) != 0;
    }

    static int Penalty(bool[,] m, int s) {
      int pen = 0;
      for (int r = 0; r < s; r++) {
        int run = 1;
        for (int c = 1; c < s; c++) {
          if (m[r, c] == m[r, c - 1]) { run++; if (run == 5) pen += 3; else if (run > 5) pen += 1; }
          else run = 1;
        }
      }
      for (int c = 0; c < s; c++) {
        int run = 1;
        for (int r = 1; r < s; r++) {
          if (m[r, c] == m[r - 1, c]) { run++; if (run == 5) pen += 3; else if (run > 5) pen += 1; }
          else run = 1;
        }
      }
      return pen;
    }

    static byte[] ComputeEcc(byte[] data, int eccLen) {
      byte[] gen = new byte[eccLen];
      gen[eccLen - 1] = 1;
      int root = 1;
      for (int i = 0; i < eccLen; i++) {
        for (int j = 0; j < eccLen; j++) {
          gen[j] = GfMul(gen[j], (byte)root);
          if (j + 1 < eccLen) gen[j] ^= gen[j + 1];
        }
        root = GfMul((byte)root, 0x02);
      }
      byte[] res = new byte[eccLen];
      foreach (byte b in data) {
        byte factor = (byte)(b ^ res[0]);
        Array.Copy(res, 1, res, 0, eccLen - 1);
        res[eccLen - 1] = 0;
        for (int j = 0; j < eccLen; j++) res[j] ^= GfMul(gen[j], factor);
      }
      return res;
    }

    static byte GfMul(byte x, byte y) {
      int z = 0;
      for (int i = 7; i >= 0; i--) {
        z = (z << 1) ^ ((z >> 7) * 0x11D);
        z ^= ((y >> i) & 1) * x;
      }
      return (byte)z;
    }
  }
}
