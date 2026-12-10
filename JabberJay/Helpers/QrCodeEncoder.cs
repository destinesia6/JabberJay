using System.Text;

namespace JabberJay.Helpers;

/// <summary>
/// Pure C# ISO/IEC 18004 QR Code encoder (Byte mode, Error Correction Level M, Versions 1-6).
/// Supports payloads up to 106 UTF-8 bytes without external dependencies.
/// </summary>
public static class QrCodeEncoder
{
  private readonly record struct VersionSpec(
    int Version,
    int Size,
    int TotalDataCodewords,
    int Blocks,
    int DataPerBlock,
    int EcPerBlock,
    int[] AlignmentPositions);

  // Versions 1..6 at ECC Level M (all versions in this range use uniform block counts).
  private static readonly VersionSpec[] VersionsM =
  [
    new(1, 21, 16, 1, 16, 10, []),
    new(2, 25, 28, 1, 28, 16, [6, 18]),
    new(3, 29, 44, 1, 44, 26, [6, 22]),
    new(4, 33, 64, 2, 32, 18, [6, 26]),
    new(5, 37, 86, 2, 43, 24, [6, 30]),
    new(6, 41, 108, 4, 27, 16, [6, 34])
  ];

  private static readonly byte[] GfExp = new byte[512];
  private static readonly byte[] GfLog = new byte[256];

  static QrCodeEncoder()
  {
    int value = 1;
    for (int i = 0; i < 255; i++)
    {
      GfExp[i] = (byte)value;
      GfExp[i + 255] = (byte)value;
      GfLog[value] = (byte)i;
      value <<= 1;
      if ((value & 0x100) != 0)
      {
        value ^= 0x11D;
      }
    }
  }

  public static bool[,] Encode(string text)
  {
    byte[] payload = Encoding.UTF8.GetBytes(text ?? string.Empty);
    VersionSpec spec = SelectVersion(payload.Length);

    byte[] dataCodewords = BuildDataCodewords(payload, spec);
    byte[] allCodewords = AppendEcAndInterleave(dataCodewords, spec);

    int size = spec.Size;
    bool[,] modules = new bool[size, size];
    bool[,] isFunction = new bool[size, size];

    DrawFunctionPatterns(modules, isFunction, spec);
    DrawCodewords(modules, isFunction, allCodewords, size);

    int bestMask = 0;
    int lowestPenalty = int.MaxValue;
    for (int mask = 0; mask < 8; mask++)
    {
      ApplyMask(modules, isFunction, mask, size);
      DrawFormatBits(modules, isFunction, mask, size);
      int penalty = ComputePenalty(modules, size);
      if (penalty < lowestPenalty)
      {
        lowestPenalty = penalty;
        bestMask = mask;
      }

      ApplyMask(modules, isFunction, mask, size);
    }

    ApplyMask(modules, isFunction, bestMask, size);
    DrawFormatBits(modules, isFunction, bestMask, size);
    return modules;
  }

  private static VersionSpec SelectVersion(int byteLength)
  {
    // Versions 1-6 Byte mode use 4-bit mode + 8-bit char count = 12 bits overhead (~2 bytes).
    foreach (VersionSpec spec in VersionsM)
    {
      if (byteLength <= spec.TotalDataCodewords - 2)
      {
        return spec;
      }
    }

    throw new ArgumentException($"QR payload length {byteLength} exceeds Version 6-M maximum (106 bytes).");
  }

  private static byte[] BuildDataCodewords(byte[] payload, VersionSpec spec)
  {
    int capacityBits = spec.TotalDataCodewords * 8;
    List<bool> bits = new(capacityBits);

    AppendBits(0b0100, 4, bits); // Byte mode indicator
    AppendBits(payload.Length, 8, bits); // 8-bit character count (Versions 1..9)

    foreach (byte b in payload)
    {
      AppendBits(b, 8, bits);
    }

    int terminator = Math.Min(4, capacityBits - bits.Count);
    for (int i = 0; i < terminator; i++)
    {
      bits.Add(false);
    }

    while (bits.Count % 8 != 0)
    {
      bits.Add(false);
    }

    byte[] codewords = new byte[spec.TotalDataCodewords];
    int byteIndex = 0;
    for (int i = 0; i < bits.Count; i += 8)
    {
      byte b = 0;
      for (int bit = 0; bit < 8; bit++)
      {
        b = (byte)((b << 1) | (bits[i + bit] ? 1 : 0));
      }

      codewords[byteIndex++] = b;
    }

    bool toggle = true;
    while (byteIndex < codewords.Length)
    {
      codewords[byteIndex++] = toggle ? (byte)0xEC : (byte)0x11;
      toggle = !toggle;
    }

    return codewords;
  }

  private static void AppendBits(int value, int bitCount, List<bool> bits)
  {
    for (int i = bitCount - 1; i >= 0; i--)
    {
      bits.Add(((value >> i) & 1) != 0);
    }
  }

  private static byte[] AppendEcAndInterleave(byte[] data, VersionSpec spec)
  {
    int blocks = spec.Blocks;
    int dataLen = spec.DataPerBlock;
    int ecLen = spec.EcPerBlock;

    byte[] gen = BuildGeneratorPolynomial(ecLen);
    byte[][] dataBlocks = new byte[blocks][];
    byte[][] ecBlocks = new byte[blocks][];

    for (int b = 0; b < blocks; b++)
    {
      dataBlocks[b] = new byte[dataLen];
      Array.Copy(data, b * dataLen, dataBlocks[b], 0, dataLen);
      ecBlocks[b] = ComputeRemainder(dataBlocks[b], gen, ecLen);
    }

    byte[] result = new byte[blocks * (dataLen + ecLen)];
    int idx = 0;
    for (int i = 0; i < dataLen; i++)
    {
      for (int b = 0; b < blocks; b++)
      {
        result[idx++] = dataBlocks[b][i];
      }
    }

    for (int i = 0; i < ecLen; i++)
    {
      for (int b = 0; b < blocks; b++)
      {
        result[idx++] = ecBlocks[b][i];
      }
    }

    return result;
  }

  private static byte[] BuildGeneratorPolynomial(int degree)
  {
    byte[] poly = [1];
    for (int i = 0; i < degree; i++)
    {
      byte[] next = new byte[poly.Length + 1];
      byte factor = GfExp[i];
      for (int j = 0; j < poly.Length; j++)
      {
        next[j] ^= poly[j];
        next[j + 1] ^= GfMul(poly[j], factor);
      }
      poly = next;
    }
    return poly;
  }

  private static byte[] ComputeRemainder(byte[] data, byte[] generator, int ecLen)
  {
    byte[] work = new byte[data.Length + ecLen];
    Array.Copy(data, work, data.Length);

    for (int i = 0; i < data.Length; i++)
    {
      byte factor = work[i];
      if (factor == 0)
      {
        continue;
      }

      for (int j = 0; j < generator.Length; j++)
      {
        work[i + j] ^= GfMul(generator[j], factor);
      }
    }

    byte[] remainder = new byte[ecLen];
    Array.Copy(work, data.Length, remainder, 0, ecLen);
    return remainder;
  }

  private static byte GfMul(byte a, byte b) =>
    a == 0 || b == 0 ? (byte)0 : GfExp[GfLog[a] + GfLog[b]];

  private static void DrawFunctionPatterns(bool[,] modules, bool[,] isFunction, VersionSpec spec)
  {
    int size = spec.Size;

    // Timing patterns (row 6 and col 6)
    for (int i = 0; i < size; i++)
    {
      bool dark = i % 2 == 0;
      SetFunctionModule(modules, isFunction, 6, i, dark);
      SetFunctionModule(modules, isFunction, i, 6, dark);
    }

    // Finder patterns + 1-module light separators
    DrawFinderPattern(modules, isFunction, 3, 3, size);
    DrawFinderPattern(modules, isFunction, 3, size - 4, size);
    DrawFinderPattern(modules, isFunction, size - 4, 3, size);

    // Alignment patterns
    foreach (int row in spec.AlignmentPositions)
    {
      foreach (int col in spec.AlignmentPositions)
      {
        bool overlapsFinder =
          (row <= 8 && col <= 8) ||
          (row <= 8 && col >= size - 8) ||
          (row >= size - 8 && col <= 8);
        if (!overlapsFinder)
        {
          DrawAlignmentPattern(modules, isFunction, row, col);
        }
      }
    }

    // Reserve format strips (will be overwritten with masked format bits)
    DrawFormatBits(modules, isFunction, 0, size);
  }

  private static void DrawFinderPattern(bool[,] modules, bool[,] isFunction, int centerRow, int centerCol, int size)
  {
    for (int dr = -4; dr <= 4; dr++)
    {
      int r = centerRow + dr;
      if ((uint)r >= (uint)size) continue;

      for (int dc = -4; dc <= 4; dc++)
      {
        int c = centerCol + dc;
        if ((uint)c >= (uint)size) continue;

        int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
        bool dark = dist != 2 && dist != 4;
        SetFunctionModule(modules, isFunction, r, c, dark);
      }
    }
  }

  private static void DrawAlignmentPattern(bool[,] modules, bool[,] isFunction, int centerRow, int centerCol)
  {
    for (int dr = -2; dr <= 2; dr++)
    {
      for (int dc = -2; dc <= 2; dc++)
      {
        int dist = Math.Max(Math.Abs(dr), Math.Abs(dc));
        SetFunctionModule(modules, isFunction, centerRow + dr, centerCol + dc, dist != 1);
      }
    }
  }

  private static void SetFunctionModule(bool[,] modules, bool[,] isFunction, int row, int col, bool dark)
  {
    modules[row, col] = dark;
    isFunction[row, col] = true;
  }

  private static void DrawFormatBits(bool[,] modules, bool[,] isFunction, int mask, int size)
  {
    // ECC Level M indicator is 0b00.
    int data = (0b00 << 3) | mask;
    int rem = data;
    for (int i = 0; i < 10; i++)
    {
      rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
    }

    int bits = ((data << 10) | rem) ^ 0x5412;

    // Copy 1 (top-left finder border)
    for (int i = 0; i <= 5; i++)
    {
      SetFunctionModule(modules, isFunction, i, 8, ((bits >> i) & 1) != 0);
    }
    SetFunctionModule(modules, isFunction, 7, 8, ((bits >> 6) & 1) != 0);
    SetFunctionModule(modules, isFunction, 8, 8, ((bits >> 7) & 1) != 0);
    SetFunctionModule(modules, isFunction, 8, 7, ((bits >> 8) & 1) != 0);
    for (int i = 9; i < 15; i++)
    {
      SetFunctionModule(modules, isFunction, 8, 14 - i, ((bits >> i) & 1) != 0);
    }

    // Copy 2 (top-right and bottom-left finder borders + dark module)
    for (int i = 0; i < 8; i++)
    {
      SetFunctionModule(modules, isFunction, 8, size - 1 - i, ((bits >> i) & 1) != 0);
    }
    for (int i = 8; i < 15; i++)
    {
      SetFunctionModule(modules, isFunction, size - 15 + i, 8, ((bits >> i) & 1) != 0);
    }
    SetFunctionModule(modules, isFunction, size - 8, 8, true);
  }

  private static void DrawCodewords(bool[,] modules, bool[,] isFunction, byte[] data, int size)
  {
    int bitIndex = 0;
    int totalBits = data.Length * 8;

    for (int right = size - 1; right >= 1; right -= 2)
    {
      if (right == 6)
      {
        right = 5;
      }

      for (int vert = 0; vert < size; vert++)
      {
        for (int j = 0; j < 2; j++)
        {
          int col = right - j;
          bool upward = ((right + 1) & 2) == 0;
          int row = upward ? size - 1 - vert : vert;
          if (isFunction[row, col] || bitIndex >= totalBits)
          {
            continue;
          }

          bool dark = ((data[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
          modules[row, col] = dark;
          bitIndex++;
        }
      }
    }
  }

  private static void ApplyMask(bool[,] modules, bool[,] isFunction, int mask, int size)
  {
    for (int r = 0; r < size; r++)
    {
      for (int c = 0; c < size; c++)
      {
        if (isFunction[r, c])
        {
          continue;
        }

        bool invert = mask switch
        {
          0 => (r + c) % 2 == 0,
          1 => r % 2 == 0,
          2 => c % 3 == 0,
          3 => (r + c) % 3 == 0,
          4 => (r / 2 + c / 3) % 2 == 0,
          5 => r * c % 2 + r * c % 3 == 0,
          6 => (r * c % 2 + r * c % 3) % 2 == 0,
          7 => ((r + c) % 2 + r * c % 3) % 2 == 0,
          _ => false
        };

        if (invert)
        {
          modules[r, c] = !modules[r, c];
        }
      }
    }
  }

  private static int ComputePenalty(bool[,] modules, int size)
  {
    int penalty = 0;

    // Rule 1: Runs of >= 5 same-color modules in rows and columns
    for (int r = 0; r < size; r++)
    {
      bool runColor = false;
      int runLen = 0;
      int finderHist = 0;
      for (int c = 0; c < size; c++)
      {
        bool val = modules[r, c];
        if (val == runColor)
        {
          runLen++;
          if (runLen == 5) penalty += 3;
          else if (runLen > 5) penalty++;
        }
        else
        {
          runColor = val;
          runLen = 1;
        }

        finderHist = ((finderHist << 1) | (val ? 1 : 0)) & 0x7FF;
        if (c >= 10 && (finderHist == 0b10111010000 || finderHist == 0b00001011101))
        {
          penalty += 40;
        }
      }
    }

    for (int c = 0; c < size; c++)
    {
      bool runColor = false;
      int runLen = 0;
      int finderHist = 0;
      for (int r = 0; r < size; r++)
      {
        bool val = modules[r, c];
        if (val == runColor)
        {
          runLen++;
          if (runLen == 5) penalty += 3;
          else if (runLen > 5) penalty++;
        }
        else
        {
          runColor = val;
          runLen = 1;
        }

        finderHist = ((finderHist << 1) | (val ? 1 : 0)) & 0x7FF;
        if (r >= 10 && (finderHist == 0b10111010000 || finderHist == 0b00001011101))
        {
          penalty += 40;
        }
      }
    }

    // Rule 2: 2x2 blocks of same color
    for (int r = 0; r < size - 1; r++)
    {
      for (int c = 0; c < size - 1; c++)
      {
        bool color = modules[r, c];
        if (modules[r, c + 1] == color && modules[r + 1, c] == color && modules[r + 1, c + 1] == color)
        {
          penalty += 3;
        }
      }
    }

    // Rule 4: Dark balance deviation from 50%
    int dark = 0;
    for (int r = 0; r < size; r++)
    {
      for (int c = 0; c < size; c++)
      {
        if (modules[r, c]) dark++;
      }
    }

    int total = size * size;
    int k = Math.Abs(dark * 20 - total) / total;
    if (k > 0)
    {
      penalty += k * 10;
    }

    return penalty;
  }
}
