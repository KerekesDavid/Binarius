using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Footman;

internal static partial class Huff
{
    // runs as long as the games' encoder writes them, which also keeps the ratio below the one Decompressor accepts
    private const int MaxRun = 30000;

    // the EA decoders have tables for codes of up to 15 bits, and the games' encoder stays within them
    private const int MaxEncodeLength = 15;

    // refinements of each first guess of the code lengths
    private const int Passes = 3;

    // an escape is a run of zero (3 bits), a clear bit and the byte
    private const int EscapeBits = 12;

    // groups with fewer repeats are counted in a table
    private const int FewRepeats = 64;

    /// <summary>
    /// Compresses into a HUFF block like the games' HUFF_encode (a 0x30FB stream with one clue symbol for runs and escapes),
    /// with optimal length-limited codes instead of its heuristic, and runs weighed with the code lengths they lead to.
    /// </summary>
    public static byte[] Encode(ReadOnlySpan<byte> src)
    {
        var n = src.Length;

        // the byte counts, and how often each byte comes with each number of repeats (the few long ones in a dictionary)
        var few = new int[FewRepeats * 256];
        var touched = new int[few.Length];
        var many = new Dictionary<long, int>();
        var usedCount = CountGroups(src, few, touched, many);

        var freq = new long[256];
        for (var u = 0; u < usedCount; u++)
        {
            var k = touched[u];
            freq[k & 0xFF] += (long)few[k] * ((k >> 8) + 1);
        }

        foreach (var (key, count) in many)
            freq[key & 0xFF] += (long)count * ((key >> 8) + 1);

        var groups = new List<Group>(usedCount + many.Count);
        for (var u = 0; u < usedCount; u++)
        {
            var k = touched[u];
            groups.Add(new Group((byte)k, k >> 8, few[k]));
        }

        foreach (var (key, count) in many)
            groups.Add(new Group((byte)key, (int)(key >> 8), count));

        // the clue is a byte value the data does not use, else the rarest one, which is then escaped wherever it appears
        var clue = 0;
        for (var v = 1; v < 256; v++)
        {
            if (freq[v] < freq[clue])
                clue = v;
        }

        // the runs are chosen with the code lengths of the last choice, which needs a first guess: the lengths of the byte
        // counts and all runs are each refined a few times, and the smallest result is written (a third guess, all literals,
        // made the files 0.002% smaller for a fifth more time)
        var counts = new long[256];
        int[] decide = null, lengths = null;
        var bestBits = long.MaxValue;
        var weighed = new List<int[]>();
        for (var start = 0; start < 2; start++)
        {
            int[] guess;
            if (start == 0)
            {
                var raw = (long[])freq.Clone();
                raw[clue] = 1;
                guess = CodeLengths(raw, clue);
            }
            else
            {
                guess = new int[256];
                guess.AsSpan().Fill(MaxEncodeLength);
                guess[clue] = 1;
            }

            for (var pass = 0; pass < Passes; pass++)
            {
                // a guess weighed already (often the starts end up at the same lengths) gives nothing new
                if (weighed.Exists(g => g.AsSpan().SequenceEqual(guess)))
                    break;
                weighed.Add(guess);

                var extra = Count(groups, clue, guess, counts);
                var next = CodeLengths(counts, clue);
                var bits = extra;
                for (var v = 0; v < 256; v++)
                    bits += counts[v] * next[v];

                if (bits < bestBits)
                {
                    bestBits = bits;
                    decide = guess;
                    lengths = next;
                }
                else if (pass > 0)
                {
                    break;
                }

                guess = next;
            }
        }

        var codes = CanonicalCodes(lengths, out var order, out var mostBits);

        // the data takes bestBits; the stream header, the code counts and the symbols take less than 8192 more
        var w = new BitWriter((int)((bestBits + 8192) / 8) + 8);
        var big = n > 0xFFFFFF;
        w.Write(big ? 0xB0FBu : 0x30FBu, 16);
        w.Write((uint)n, big ? 32 : 24);
        w.Write((uint)clue, 8);

        for (var length = 1; length <= mostBits; length++)
        {
            var count = 0u;
            foreach (var s in order)
            {
                if (lengths[s] == length)
                    count++;
            }

            WriteNumber(ref w, count);
        }

        // the symbols in code order, each as the number of unused values skipped from the one before
        var used = new bool[256];
        var symbol = 255;
        foreach (var s in order)
        {
            var skip = 0u;
            for (var v = (symbol + 1) & 0xFF; v != s; v = (v + 1) & 0xFF)
            {
                if (!used[v])
                    skip++;
            }

            used[s] = true;
            symbol = s;
            WriteNumber(ref w, skip);
        }

        // the data: each byte, then its repeats as runs where they were chosen so, else as literals
        var clueCode = codes[clue];
        var clueLength = lengths[clue];
        var packed = new uint[256];
        for (var v = 0; v < 256; v++)
            packed[v] = ((uint)lengths[v] << 16) | codes[v];

        for (var i = 0; i < n;)
        {
            i = WritePlain(src, i, clue, decide, packed, ref w);
            if (i >= n)
                break;

            var b = src[i];
            var j = i + 1;
            while (j < n && src[j] == b)
                j++;

            var escape = b == clue;
            WriteByte(ref w, b, escape, codes[b], lengths[b], clueCode, clueLength);
            for (var left = j - i - 1; left > 0;)
            {
                var run = Math.Min(left, MaxRun);
                left -= run;
                if (IsRun(decide, clue, b, run))
                {
                    w.Write(clueCode, clueLength);
                    WriteNumber(ref w, (uint)run);
                }
                else
                {
                    for (var k = 0; k < run; k++)
                        WriteByte(ref w, b, escape, codes[b], lengths[b], clueCode, clueLength);
                }
            }

            i = j;
        }

        // the end: the clue, a run of zero, a set bit, then a clear one and seven to fill the last byte, as the games write it
        w.Write(clueCode, clueLength);
        WriteNumber(ref w, 0);
        w.Write(2, 2);
        w.Write(0, 7);

        var payload = w.Length;
        var block = new byte[LzHeader.Size + payload];
        Compressor.WriteHeader(block, (uint)CompressionType.HUFF, 1, n, payload);
        w.CopyTo(block.AsSpan(LzHeader.Size));
        return block;
    }

    // counts the groups of a byte and its repeats into few (by repeats, then byte) and many (long repeats), and lists the
    // entries of few that are used; returns how many. Its own method, so that the loop's values stay in registers even in a
    // 32 bit program
    private static int CountGroups(ReadOnlySpan<byte> src, int[] few, int[] used, Dictionary<long, int> many)
    {
        var usedCount = 0;
        var n = src.Length;
        var i = 0;
        while (i < n)
        {
            var b = src[i];
            var j = i + 1;
            if (j >= n || src[j] != b)
            {
                if (few[b]++ == 0)
                    used[usedCount++] = b;
                i = j;
                continue;
            }

            while (j < n && src[j] == b)
                j++;

            var repeats = j - i - 1;
            if (repeats < FewRepeats)
            {
                var k = (repeats << 8) | b;
                if (few[k]++ == 0)
                    used[usedCount++] = k;
            }
            else
            {
                var key = ((long)repeats << 8) | b;
                many.TryGetValue(key, out var c);
                many[key] = c + 1;
            }

            i = j;
        }

        return usedCount;
    }

    private readonly struct Group
    {
        public readonly byte Byte;
        public readonly int Repeats;
        public readonly int Count;

        public Group(byte b, int repeats, int count)
        {
            Byte = b;
            Repeats = repeats;
            Count = count;
        }
    }

    // whether repeats are cheaper as a run than as literals, with the given code lengths
    private static bool IsRun(int[] lengths, int clue, int b, int run)
    {
        var clueLength = lengths[clue] > 0 ? lengths[clue] : 8;
        var literalBits = b == clue ? clueLength + EscapeBits : lengths[b];
        return lengths[b] == 0 || clueLength + NumberBits((uint)run) < (long)run * literalBits;
    }

    // counts the symbols the data takes with the runs chosen by the given code lengths; returns the bits besides their codes
    private static long Count(List<Group> groups, int clue, int[] lengths, long[] counts)
    {
        Array.Clear(counts, 0, counts.Length);
        long extra = 3 + 9; // the end: a run of zero, the end bit and the fill

        foreach (var g in groups)
        {
            var escape = g.Byte == clue;
            counts[g.Byte] += g.Count;
            if (escape)
                extra += (long)EscapeBits * g.Count;

            for (var left = g.Repeats; left > 0;)
            {
                var run = Math.Min(left, MaxRun);
                left -= run;
                if (IsRun(lengths, clue, g.Byte, run))
                {
                    counts[clue] += g.Count;
                    extra += (long)NumberBits((uint)run) * g.Count;
                }
                else
                {
                    counts[g.Byte] += (long)run * g.Count;
                    if (escape)
                        extra += (long)EscapeBits * run * g.Count;
                }
            }
        }

        counts[clue]++; // the end
        return extra;
    }

    // writes the bytes from i, with their repeats as literals, until the clue or repeats chosen to be a run; returns where it
    // stopped. Its own method with the bits in locals, so that they stay in registers even in a 32 bit program
    private static int WritePlain(ReadOnlySpan<byte> src, int i, int clue, int[] decide, uint[] packed, ref BitWriter w)
    {
        var data = w.Data;
        var pos = w.Pos;
        var bits = w.Bits;
        var count = w.Count;
        var n = src.Length;

        while (i < n)
        {
            var b = src[i];
            if (b == clue)
                break;

            var j = i + 1;
            while (j < n && src[j] == b)
                j++;

            var repeats = j - i - 1;
            if (repeats > 0 && (repeats > MaxRun || IsRun(decide, clue, b, repeats)))
                break;

            var entry = packed[b];
            var length = (int)(entry >> 16);
            var code = entry & 0xFFFF;
            i = j;

            for (var k = 0; k <= repeats; k++)
            {
                var free = 32 - count;
                if (length < free)
                {
                    bits = (bits << length) | code;
                    count += length;
                    continue;
                }

                // a full word; the bits above the count are left over from earlier words and are shifted out here
                var rest = length - free;
                BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(pos), (bits << free) | (code >> rest));
                pos += 4;
                bits = code;
                count = rest;
            }
        }

        w.Pos = pos;
        w.Bits = count == 0 ? 0 : bits & (uint.MaxValue >> (32 - count));
        w.Count = count;
        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteByte(ref BitWriter w, byte b, bool escape, uint code, int length, uint clueCode, int clueLength)
    {
        if (escape)
        {
            // the clue, a run of zero, a clear bit and the byte
            w.Write(clueCode, clueLength);
            w.Write(4, 3);
            w.Write(b, 9);
        }
        else
        {
            w.Write(code, length);
        }
    }

    // a number as the decoder's ReadNumber reads it: 0..3 as 1xx, larger ones as n - 2 zeros, a one and n bits
    private static void WriteNumber(ref BitWriter w, uint value)
    {
        if (value < 4)
        {
            w.Write(4 | value, 3);
            return;
        }

        var bits = NumberWidth(value);
        w.Write(1, bits - 1);
        w.Write(value - ((1u << bits) - 4), bits);
    }

    private static int NumberBits(uint value) => value < (uint)SmallNumberBits.Length ? SmallNumberBits[value] : 2 * NumberWidth(value) - 1;

    // the bits of the numbers below 64, which most runs are
    private static readonly byte[] SmallNumberBits = BuildSmallNumberBits();

    private static byte[] BuildSmallNumberBits()
    {
        var table = new byte[64];
        for (var v = 0u; v < table.Length; v++)
            table[v] = (byte)(v < 4 ? 3 : 2 * NumberWidth(v) - 1);
        return table;
    }

    private static int NumberWidth(uint value)
    {
        var bits = 3;
        while (value >= (1u << (bits + 1)) - 4)
            bits++;
        return bits;
    }

    /// <summary>
    /// Code lengths of at most 15 bits for every used symbol (the clue always counts): Huffman's, or package-merge's when a
    /// Huffman code would be longer. Both are optimal and complete as the decoder needs; a lone symbol gets a partner.
    /// </summary>
    private static int[] CodeLengths(long[] counts, int clue)
    {
        // the leaves sorted by count (at least 1, so the clue and the partner of a lone symbol count), then by value
        var keys = new long[257];
        var m = 0;
        for (var v = 0; v < 256; v++)
        {
            if (counts[v] > 0 || v == clue)
                keys[m++] = (Math.Max(counts[v], 1) << 8) | (long)v;
        }

        if (m == 1)
            keys[m++] = (1L << 8) | (long)((clue + 1) & 0xFF);

        Array.Sort(keys, 0, m);

        // Huffman's code, built with two queues (the sorted leaves, and the joined nodes, which come out sorted); it is the
        // answer unless it is longer than 15 bits
        var weight = new long[2 * m];
        var parent = new int[2 * m];
        for (var i = 0; i < m; i++)
            weight[i] = keys[i] >> 8;

        int nextLeaf = 0, nextNode = m, joined = m;
        while (joined < 2 * m - 1)
        {
            for (var k = 0; k < 2; k++)
            {
                var pick = nextLeaf < m && (nextNode >= joined || weight[nextLeaf] <= weight[nextNode]) ? nextLeaf++ : nextNode++;
                weight[joined] += weight[pick];
                parent[pick] = joined;
            }

            joined++;
        }

        var depth = new int[2 * m - 1];
        var longest = 0;
        for (var i = 2 * m - 3; i >= 0; i--)
        {
            depth[i] = depth[parent[i]] + 1;
            if (i < m && depth[i] > longest)
                longest = depth[i];
        }

        var lengths = new int[256];
        if (longest <= MaxEncodeLength)
        {
            for (var i = 0; i < m; i++)
                lengths[(int)(keys[i] & 0xFF)] = depth[i];
            return lengths;
        }

        // each level merges the leaves with the pairs of the level before; only whether an item is a leaf is kept, since the
        // items taken from every level are its cheapest ones, and the leaves among them are the cheapest leaves
        var width = 2 * m;
        var isLeaf = new bool[MaxEncodeLength * width];
        var previous = new long[width];
        var current = new long[width];
        var previousCount = 0;
        for (var level = 0; level < MaxEncodeLength; level++)
        {
            var pairs = previousCount / 2;
            int a = 0, p = 0, at = 0;
            while (a < m || p < pairs)
            {
                var pair = p < pairs ? previous[2 * p] + previous[2 * p + 1] : long.MaxValue;
                var leaf = keys[a < m ? a : 0] >> 8;
                if (a < m && leaf <= pair)
                {
                    current[at] = leaf;
                    isLeaf[level * width + at++] = true;
                    a++;
                }
                else
                {
                    current[at++] = pair;
                    p++;
                }
            }

            (previous, current) = (current, previous);
            previousCount = at;
        }

        // the 2m - 2 cheapest items of the last level; a leaf's length is the number of levels it is taken from
        var take = 2 * m - 2;
        for (var level = MaxEncodeLength - 1; level >= 0 && take > 0; level--)
        {
            var leafCount = 0;
            for (var i = 0; i < take; i++)
            {
                if (isLeaf[level * width + i])
                    leafCount++;
            }

            for (var i = 0; i < leafCount; i++)
                lengths[(int)(keys[i] & 0xFF)]++;

            take = 2 * (take - leafCount);
        }

        return lengths;
    }

    // canonical codes as the decoder builds them: by length, and by value within a length
    private static uint[] CanonicalCodes(int[] lengths, out int[] order, out int mostBits)
    {
        var list = new List<int>();
        for (var v = 0; v < 256; v++)
        {
            if (lengths[v] > 0)
                list.Add(v);
        }

        list.Sort((a, b) => lengths[a] != lengths[b] ? lengths[a].CompareTo(lengths[b]) : a.CompareTo(b));
        order = list.ToArray();

        var codes = new uint[256];
        uint code = 0;
        var length = 0;
        foreach (var s in order)
        {
            while (length < lengths[s])
            {
                code <<= 1;
                length++;
            }

            codes[s] = code++;
        }

        mostBits = length;
        return codes;
    }

    // a big-endian bit stream; 32 bit arithmetic only, since the 32 bit programs that use Footman would emulate 64 bit shifts
    private struct BitWriter
    {
        // public, so the data loop can work on copies in locals; the buffer is sized for the whole stream
        public byte[] Data;
        public int Pos;
        public uint Bits; // the last Count bits written, below a full word
        public int Count;

        public BitWriter(int capacity)
        {
            Data = new byte[Math.Max(capacity, 64)];
            Pos = 0;
            Bits = 0;
            Count = 0;
        }

        public int Length => Pos + (Count + 7) / 8;

        // values of 1 to 32 bits (none for 0); whole 32 bit words are stored as soon as they are complete
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Write(uint value, int count)
        {
            if (count == 0)
                return;

            if (count < 32)
                value &= (1u << count) - 1;

            var free = 32 - Count;
            if (count < free)
            {
                Bits = (Bits << count) | value;
                Count += count;
                return;
            }

            var rest = count - free;
            var word = (Count == 0 ? 0 : Bits << free) | (value >> rest);
            if (Pos + 4 > Data.Length)
                Array.Resize(ref Data, Data.Length * 2);

            Data[Pos] = (byte)(word >> 24);
            Data[Pos + 1] = (byte)(word >> 16);
            Data[Pos + 2] = (byte)(word >> 8);
            Data[Pos + 3] = (byte)word;
            Pos += 4;
            Bits = rest == 0 ? 0 : value & ((1u << rest) - 1);
            Count = rest;
        }

        public void CopyTo(Span<byte> target)
        {
            Data.AsSpan(0, Pos).CopyTo(target);
            for (var left = Count; left > 0; left -= 8)
                target[Pos + (Count - left) / 8] = (byte)(left >= 8 ? Bits >> (left - 8) : Bits << (8 - left));
        }
    }
}
