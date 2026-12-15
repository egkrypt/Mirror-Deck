using System.Text;

namespace MirrorDeck.Core;

/// <summary>
/// Pure ISO/IEC 18004 QR Code encoder (Version 4, ECC Level M, byte mode, 33x33 modules).
/// Supports up to 62 UTF-8 bytes without external dependencies.
/// </summary>
public static class QrCodeGenerator
{
    public const int MatrixSize = 33;
    public const int MaxUtf8Bytes = 62;

    private const int TotalCodewords = 100;
    private const int DataCodewords = 64;
    private const int BlockCount = 2;
    private const int BlockDataCodewords = 32;
    private const int BlockEcCodewords = 18;
    private const int RemainderBits = 7;

    private static readonly byte[] GfExp = new byte[512];
    private static readonly byte[] GfLog = new byte[256];
    private static readonly byte[] RsGenerator18 = BuildRsGenerator(BlockEcCodewords);

    static QrCodeGenerator()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            GfExp[i] = (byte)x;
            GfLog[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++)
            GfExp[i] = GfExp[i - 255];
    }

    public static bool[,] Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] payload = Encoding.UTF8.GetBytes(text);
        if (payload.Length > MaxUtf8Bytes)
            throw new ArgumentException($"QR payload exceeds {MaxUtf8Bytes} UTF-8 bytes ({payload.Length}).", nameof(text));

        byte[] data = BuildDataCodewords(payload);
        byte[] allCodewords = InterleaveWithEcc(data);

        bool[,] baseModules = new bool[MatrixSize, MatrixSize];
        bool[,] isFunction = new bool[MatrixSize, MatrixSize];
        PlaceFunctionPatterns(baseModules, isFunction);
        PlaceCodewords(baseModules, isFunction, allCodewords);

        int bestMask = 0;
        int bestPenalty = int.MaxValue;
        bool[,]? bestResult = null;
        for (int mask = 0; mask < 8; mask++)
        {
            var candidate = ApplyMaskAndFormat(baseModules, isFunction, mask);
            int penalty = ComputePenalty(candidate);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
                bestResult = candidate;
            }
        }
        _ = bestMask;
        return bestResult!;
    }

    public static int ComputeFormatBits(int mask)
    {
        // ECC level M = 00 -> 5-bit data = (0 << 3) | (mask & 7)
        int data = mask & 7;
        int rem = data << 10;
        for (int i = 4; i >= 0; i--)
        {
            if (((rem >> (i + 10)) & 1) != 0)
                rem ^= 0x537 << i;
        }
        return ((data << 10) | rem) ^ 0x5412;
    }

    private static byte[] BuildDataCodewords(byte[] payload)
    {
        var bits = new List<bool>(DataCodewords * 8);
        void AppendBits(int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
                bits.Add(((value >> i) & 1) != 0);
        }

        AppendBits(0b0100, 4); // Byte mode indicator
        AppendBits(payload.Length, 8); // Char count (8-bit for Version 1-9 byte mode)
        foreach (byte b in payload) AppendBits(b, 8);

        int maxDataBits = DataCodewords * 8;
        int term = Math.Min(4, maxDataBits - bits.Count);
        AppendBits(0, term);
        while (bits.Count % 8 != 0) bits.Add(false);

        byte[] result = new byte[DataCodewords];
        int byteCount = bits.Count / 8;
        for (int i = 0; i < byteCount; i++)
        {
            byte v = 0;
            for (int b = 0; b < 8; b++)
                if (bits[i * 8 + b]) v |= (byte)(1 << (7 - b));
            result[i] = v;
        }
        for (int i = byteCount; i < DataCodewords; i++)
            result[i] = ((i - byteCount) % 2 == 0) ? (byte)0xEC : (byte)0x11;

        return result;
    }

    private static byte[] InterleaveWithEcc(byte[] data)
    {
        var blocks = new byte[BlockCount][];
        var eccs = new byte[BlockCount][];
        for (int b = 0; b < BlockCount; b++)
        {
            blocks[b] = new byte[BlockDataCodewords];
            Array.Copy(data, b * BlockDataCodewords, blocks[b], 0, BlockDataCodewords);
            eccs[b] = ComputeReedSolomonEcc(blocks[b]);
        }

        var result = new byte[TotalCodewords];
        int pos = 0;
        for (int i = 0; i < BlockDataCodewords; i++)
            for (int b = 0; b < BlockCount; b++)
                result[pos++] = blocks[b][i];
        for (int i = 0; i < BlockEcCodewords; i++)
            for (int b = 0; b < BlockCount; b++)
                result[pos++] = eccs[b][i];
        return result;
    }

    private static byte GfMul(byte a, byte b) =>
        (a == 0 || b == 0) ? (byte)0 : GfExp[GfLog[a] + GfLog[b]];

    private static byte[] BuildRsGenerator(int degree)
    {
        var g = new byte[degree];
        g[degree - 1] = 1;
        byte root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                g[j] = GfMulStatic(g[j], root);
                if (j + 1 < degree) g[j] ^= g[j + 1];
            }
            root = (byte)((root << 1) ^ ((root & 0x80) != 0 ? 0x1D : 0));
        }
        return g;

        static byte GfMulStatic(byte x, byte y)
        {
            byte r = 0;
            for (int i = 0; i < 8; i++)
            {
                if ((y & 1) != 0) r ^= x;
                bool hi = (x & 0x80) != 0;
                x <<= 1;
                if (hi) x ^= 0x1D;
                y >>= 1;
            }
            return r;
        }
    }

    private static byte[] ComputeReedSolomonEcc(byte[] data)
    {
        var rem = new byte[BlockEcCodewords];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, BlockEcCodewords - 1);
            rem[BlockEcCodewords - 1] = 0;
            for (int j = 0; j < BlockEcCodewords; j++)
                rem[j] ^= GfMul(RsGenerator18[j], factor);
        }
        return rem;
    }

    private static void PlaceFunctionPatterns(bool[,] modules, bool[,] isFunction)
    {
        void SetFunc(int r, int c, bool dark)
        {
            modules[r, c] = dark;
            isFunction[r, c] = true;
        }

        void DrawFinder(int top, int left)
        {
            for (int dr = -1; dr <= 7; dr++)
            {
                for (int dc = -1; dc <= 7; dc++)
                {
                    int r = top + dr, c = left + dc;
                    if (r < 0 || r >= MatrixSize || c < 0 || c >= MatrixSize) continue;
                    int dist = Math.Max(Math.Abs(dr - 3), Math.Abs(dc - 3));
                    bool dark = dist != 2 && dist != 4;
                    SetFunc(r, c, dark);
                }
            }
        }

        DrawFinder(0, 0);
        DrawFinder(0, MatrixSize - 7);
        DrawFinder(MatrixSize - 7, 0);

        // Single alignment pattern for Version 4 at (26, 26)
        for (int dr = -2; dr <= 2; dr++)
            for (int dc = -2; dc <= 2; dc++)
                SetFunc(26 + dr, 26 + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);

        // Timing strips
        for (int i = 8; i < MatrixSize - 8; i++)
        {
            bool dark = i % 2 == 0;
            SetFunc(6, i, dark);
            SetFunc(i, 6, dark);
        }

        // Fixed dark module and reserved format areas
        SetFunc(25, 8, true);
        for (int i = 0; i <= 8; i++)
        {
            if (i != 6) { isFunction[8, i] = true; isFunction[i, 8] = true; }
        }
        for (int i = MatrixSize - 8; i < MatrixSize; i++) isFunction[8, i] = true;
        for (int i = MatrixSize - 7; i < MatrixSize; i++) isFunction[i, 8] = true;
    }

    private static void PlaceCodewords(bool[,] modules, bool[,] isFunction, byte[] allCodewords)
    {
        int totalBits = allCodewords.Length * 8 + RemainderBits;
        int bitIdx = 0;
        int dir = -1;
        for (int right = MatrixSize - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < MatrixSize; step++)
            {
                int r = dir < 0 ? MatrixSize - 1 - step : step;
                for (int colOffset = 0; colOffset < 2; colOffset++)
                {
                    int c = right - colOffset;
                    if (isFunction[r, c]) continue;
                    bool bit = false;
                    if (bitIdx < allCodewords.Length * 8)
                        bit = ((allCodewords[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                    modules[r, c] = bit;
                    bitIdx++;
                }
            }
            dir = -dir;
        }
        if (bitIdx != totalBits)
            throw new InvalidOperationException($"QR bit placement mismatch: placed {bitIdx}, expected {totalBits}.");
    }

    private static bool[,] ApplyMaskAndFormat(bool[,] baseModules, bool[,] isFunction, int mask)
    {
        var result = new bool[MatrixSize, MatrixSize];
        for (int r = 0; r < MatrixSize; r++)
        {
            for (int c = 0; c < MatrixSize; c++)
            {
                bool val = baseModules[r, c];
                if (!isFunction[r, c] && IsMasked(mask, r, c))
                    val = !val;
                result[r, c] = val;
            }
        }

        int fmt = ComputeFormatBits(mask);
        for (int i = 0; i < 15; i++)
        {
            bool dark = ((fmt >> i) & 1) != 0;
            // Copy 1: top-left
            if (i < 6) result[i, 8] = dark;
            else if (i < 8) result[i + 1, 8] = dark;
            else if (i == 8) result[8, 7] = dark;
            else result[8, 14 - i] = dark;

            // Copy 2: top-right & bottom-left
            if (i < 8) result[8, MatrixSize - 1 - i] = dark;
            else result[MatrixSize - 15 + i, 8] = dark;
        }
        return result;
    }

    private static bool IsMasked(int mask, int r, int c) => mask switch
    {
        0 => (r + c) % 2 == 0,
        1 => r % 2 == 0,
        2 => c % 3 == 0,
        3 => (r + c) % 3 == 0,
        4 => ((r / 2) + (c / 3)) % 2 == 0,
        5 => ((r * c) % 2) + ((r * c) % 3) == 0,
        6 => (((r * c) % 2) + ((r * c) % 3)) % 2 == 0,
        _ => (((r + c) % 2) + ((r * c) % 3)) % 2 == 0
    };

    private static int ComputePenalty(bool[,] m)
    {
        int penalty = 0;
        // Rule 1: 5+ consecutive same-color modules in row or column
        for (int i = 0; i < MatrixSize; i++)
        {
            int runRow = 1, runCol = 1;
            for (int j = 1; j < MatrixSize; j++)
            {
                if (m[i, j] == m[i, j - 1]) runRow++;
                else { if (runRow >= 5) penalty += 3 + (runRow - 5); runRow = 1; }

                if (m[j, i] == m[j - 1, i]) runCol++;
                else { if (runCol >= 5) penalty += 3 + (runCol - 5); runCol = 1; }
            }
            if (runRow >= 5) penalty += 3 + (runRow - 5);
            if (runCol >= 5) penalty += 3 + (runCol - 5);
        }

        // Rule 2: 2x2 same-color blocks
        for (int r = 0; r < MatrixSize - 1; r++)
            for (int c = 0; c < MatrixSize - 1; c++)
                if (m[r, c] == m[r, c + 1] && m[r, c] == m[r + 1, c] && m[r, c] == m[r + 1, c + 1])
                    penalty += 3;

        // Rule 4: dark module balance around 50%
        int darkCount = 0;
        for (int r = 0; r < MatrixSize; r++)
            for (int c = 0; c < MatrixSize; c++)
                if (m[r, c]) darkCount++;
        int total = MatrixSize * MatrixSize;
        int pct = darkCount * 100 / total;
        int diff = Math.Abs(pct - 50) / 5;
        penalty += diff * 10;
        return penalty;
    }
}
