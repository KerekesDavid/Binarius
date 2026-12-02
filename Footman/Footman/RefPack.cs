using System;

namespace Footman;

/// <summary>Standard EA RefPack stream (0x10FB, optionally 0x11FB with a compressed size field and 0x80 for 4 byte sizes).</summary>
internal static class RefPack
{
    // the three copy commands: 2 bytes (length 3..10, distance up to 1024), 3 bytes (4..67, 16384), 4 bytes (5..1028, 131072)
    private const int Distance2 = 1024, Distance3 = 16384, Distance4 = 131072;
    private const int Length2 = 10, Length3 = 67, Length4 = 1028;

    private const int HashBits = 16;
    private const int ChainDepth = 1024; // candidates looked at; four times as many gain 0.1%
    private const int Ring = 1 << 18; // a power of two above Distance4, the size of the chain ring
    private const int MaxLiteralRun = 112;

    public static byte[] Decode(byte[] d, int pos, int end, int outSize)
    {
        if (pos + 2 > end)
            return null;

        var flags = (d[pos] << 8) | d[pos + 1];
        if ((flags & 0x7EFF) != 0x10FB)
            return null;

        pos += 2;
        var sizeBytes = (flags & 0x8000) != 0 ? 4 : 3;
        pos += (flags & 0x0100) != 0 ? 2 * sizeBytes : sizeBytes; // compressed size (optional) + decompressed size

        var o = new byte[outSize];
        var op = 0;

        while (pos < end && op < outSize)
        {
            int b0 = d[pos++];
            int plain, copyLen = 0, copyOff = 0;

            if (b0 < 0x80)
            {
                if (pos + 1 > end)
                    return null;
                int b1 = d[pos++];
                plain = b0 & 3;
                copyLen = ((b0 & 0x1C) >> 2) + 3;
                copyOff = ((b0 & 0x60) << 3) + b1 + 1;
            }
            else if (b0 < 0xC0)
            {
                if (pos + 2 > end)
                    return null;
                int b1 = d[pos++], b2 = d[pos++];
                plain = b1 >> 6;
                copyLen = (b0 & 0x3F) + 4;
                copyOff = ((b1 & 0x3F) << 8) + b2 + 1;
            }
            else if (b0 < 0xE0)
            {
                if (pos + 3 > end)
                    return null;
                int b1 = d[pos++], b2 = d[pos++], b3 = d[pos++];
                plain = b0 & 3;
                copyLen = ((b0 & 0x0C) << 6) + b3 + 5;
                copyOff = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1;
            }
            else if (b0 < 0xFC)
            {
                plain = ((b0 & 0x1F) << 2) + 4;
            }
            else
            {
                plain = b0 & 3;
            }

            if (pos + plain > end)
                return null;

            if (plain > outSize - op)
                plain = outSize - op;
            Copy.Literals(d, pos, o, ref op, plain);
            pos += plain;

            if (copyOff > op)
                return null;

            if (copyLen > outSize - op)
                copyLen = outSize - op;

            Copy.Back(o, ref op, copyOff, copyLen);

            if (b0 >= 0xFC)
                break;
        }

        return op == outSize ? o : null;
    }

    /// <summary>
    /// Compresses into an RFPK block. Like the games' REFPACK_Compress it searches a hash chain over the last 128 KB and
    /// weighs each copy by the bytes it saves, but it takes a copy one byte later when that one saves more (lazy matching).
    /// </summary>
    public static byte[] Encode(ReadOnlySpan<byte> src)
    {
        var n = src.Length;
        var big = n >= 0x1000000;
        var sizeBytes = big ? 4 : 3;

        // all literals: a command byte per 112, the stream header and the end command
        var o = new byte[LzHeader.Size + 2 + sizeBytes + n + n / MaxLiteralRun + 2];
        var op = LzHeader.Size;
        o[op++] = big ? (byte)0x90 : (byte)0x10;
        o[op++] = 0xFB;
        for (var b = sizeBytes - 1; b >= 0; b--)
            o[op++] = (byte)(n >> (8 * b));

        var finder = new MatchFinder(src);
        var literalStart = 0; // the first source byte not written yet
        var i = 0;
        var (length, distance, saved) = finder.Find(0);
        while (i < n)
        {
            if (saved > 0 && i + 1 < n)
            {
                var next = finder.Find(i + 1);
                if (next.Saved > saved)
                {
                    i++;
                    (length, distance, saved) = next;
                    continue;
                }
            }

            if (saved <= 0)
            {
                i++;
                if (i < n)
                    (length, distance, saved) = finder.Find(i);
                continue;
            }

            // the literals before the copy: runs of 4 to 112, and the last 0 to 3 in the copy command
            var literals = i - literalStart;
            while (literals > 3)
            {
                var run = Math.Min(literals & ~3, MaxLiteralRun);
                o[op++] = (byte)(0xE0 | ((run >> 2) - 1));
                src.Slice(literalStart, run).CopyTo(o.AsSpan(op));
                op += run;
                literalStart += run;
                literals -= run;
            }

            var offset = distance - 1;
            if (length <= Length2 && offset < Distance2)
            {
                o[op++] = (byte)(((offset >> 3) & 0x60) | ((length - 3) << 2) | literals);
                o[op++] = (byte)offset;
            }
            else if (length <= Length3 && offset < Distance3)
            {
                o[op++] = (byte)(0x80 | (length - 4));
                o[op++] = (byte)((literals << 6) | (offset >> 8));
                o[op++] = (byte)offset;
            }
            else
            {
                o[op++] = (byte)(0xC0 | ((offset >> 12) & 0x10) | (((length - 5) >> 6) & 0x0C) | literals);
                o[op++] = (byte)(offset >> 8);
                o[op++] = (byte)offset;
                o[op++] = (byte)(length - 5);
            }

            src.Slice(literalStart, literals).CopyTo(o.AsSpan(op));
            op += literals;
            i += length;
            literalStart = i;
            if (i < n)
                (length, distance, saved) = finder.Find(i);
        }

        var rest = n - literalStart;
        while (rest > 3)
        {
            var run = Math.Min(rest & ~3, MaxLiteralRun);
            o[op++] = (byte)(0xE0 | ((run >> 2) - 1));
            src.Slice(literalStart, run).CopyTo(o.AsSpan(op));
            op += run;
            literalStart += run;
            rest -= run;
        }

        o[op++] = (byte)(0xFC | rest);
        src.Slice(literalStart, rest).CopyTo(o.AsSpan(op));
        op += rest;

        Compressor.WriteHeader(o, (uint)CompressionType.RFPK, 1, n, op - LzHeader.Size);
        Array.Resize(ref o, op);
        return o;
    }

    private ref struct MatchFinder
    {
        private readonly ReadOnlySpan<byte> _src;
        private readonly int[] _head;
        private readonly int[] _chain;
        private int _inserted;

        public MatchFinder(ReadOnlySpan<byte> src)
        {
            _src = src;
            _head = new int[1 << HashBits];
            _head.AsSpan().Fill(-1);
            _chain = new int[Ring];
            _inserted = 0;
        }

        // the copy for the bytes at i that saves the most bytes over literals, with the shortest command that holds it;
        // positions before i are added to the chain first
        public (int Length, int Distance, int Saved) Find(int i)
        {
            var src = _src;
            var n = src.Length;
            for (; _inserted < i; _inserted++)
            {
                if (_inserted + 3 <= n)
                {
                    var h = Hash(src, _inserted);
                    _chain[_inserted & (Ring - 1)] = _head[h];
                    _head[h] = _inserted;
                }
            }

            int length = 0, distance = 0, saved = 0, longest = 0;
            var left = n - i;
            if (left < 3)
                return (0, 0, 0);

            var max = Math.Min(Length4, left);
            var candidate = _head[Hash(src, i)];
            for (var depth = 0; candidate >= 0 && depth < ChainDepth; depth++)
            {
                var back = i - candidate;
                if (back > Distance4)
                    break;

                // a nearer copy of the same length was weighed already; only a longer one can save more
                if (src[candidate + longest] == src[i + longest])
                {
                    var l = Jdlz.MatchLength(src, candidate, i, max);
                    if (l > longest)
                    {
                        longest = l;
                        Weigh(ref length, ref distance, ref saved, Math.Min(l, Length2), back, back <= Distance2 ? 2 : 0, 3);
                        Weigh(ref length, ref distance, ref saved, Math.Min(l, Length3), back, back <= Distance3 ? 3 : 0, 4);
                        Weigh(ref length, ref distance, ref saved, l, back, 4, 5);
                        if (l >= max)
                            break;
                    }
                }

                candidate = _chain[candidate & (Ring - 1)];
            }

            return (length, distance, saved);
        }

        // a copy of the given length with a command of the given size (0 when the distance is out of its reach)
        private static void Weigh(ref int length, ref int distance, ref int saved, int l, int back, int command, int minimum)
        {
            if (command == 0 || l < minimum)
                return;

            var s = l - command;
            if (s > saved || (s == saved && l > length))
            {
                length = l;
                distance = back;
                saved = s;
            }
        }
    }

    private static int Hash(ReadOnlySpan<byte> s, int i) => (int)((uint)((s[i] << 16) | (s[i + 1] << 8) | s[i + 2]) * 2654435761u >> (32 - HashBits));
}
