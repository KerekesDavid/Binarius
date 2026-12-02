using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Footman;

/// <summary>EA "HUFF" block decoder (big-endian bit reader, canonical codes with a run-length/escape "clue" symbol).</summary>
internal static partial class Huff
{
    private const int MaxCodeLength = 16;
    private const int MaxNumberBits = 31;

    // codes of up to this many bits are decoded with one table lookup; longer ones (rare) through the length limits
    private const int TableBits = 12;

    // payloads from this size get the table of symbol pairs too; for smaller ones building it takes longer than it saves
    private const int PairPayload = 8192;

    // bytes the fast loop of one call may read, so that its bit positions fit in an int
    private const int MaxPlainBytes = 0x0FFFFFF0;

    // the bit stream, read big-endian into a left-aligned 32 bit window that holds at least 25 bits after each read
    private struct BitReader
    {
        // bytes past the stored size the stream may read before it counts as truncated
        private const int Slack = 4;

        public readonly byte[] Data;
        public readonly int Start;
        public readonly int End;
        public int Pos;
        public uint Bits;
        public int Avail;

        public BitReader(byte[] data, int start, int end)
        {
            Data = data;
            Start = start;
            End = end;
            Pos = start;
            Bits = 0;
            Avail = 0;
            Fill();
        }

        public bool Overrun => (Pos - Start) * 8L - Avail > (End - Start + Slack) * 8L;

        // bytes past the end of the array read as zero
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Fill()
        {
            while (Avail <= 24)
            {
                var b = (uint)Pos < (uint)Data.Length ? Data[Pos] : 0u;
                Bits |= b << (24 - Avail);
                Pos++;
                Avail += 8;
            }
        }

        /// <summary>
        /// Continues at the given bit counted from the given byte (a bit position counted from the start of an array of
        /// more than 256 MB would not fit in an int).
        /// </summary>
        public void Seek(int first, int bit)
        {
            Pos = first + (bit >> 3);
            Bits = 0;
            Avail = 0;
            Fill();
            Bits <<= bit & 7;
            Avail -= bit & 7;
            Fill();
        }

        /// <summary>Reads 0 to 16 bits.</summary>
        public uint ReadBits(int n)
        {
            if (n == 0)
                return 0;

            var result = Bits >> (32 - n);
            Bits <<= n;
            Avail -= n;
            Fill();
            return result;
        }

        /// <summary>Reads an Elias-gamma like number; false when it is longer than 31 bits (corrupt stream).</summary>
        public bool ReadNumber(out uint result)
        {
            result = 0;
            if ((int)Bits < 0)
            {
                result = ReadBits(3) - 4;
                return true;
            }

            var n = 2;
            // 16 or more leading zeros: like the reference decoder this counts n = z + 3 (the first branch and HUFF_writenum use z + 2).
            // Kept on purpose, unverifiable: it needs numbers of 2^18 or more (runs of 262k bytes), so no real data reaches it.
            if ((Bits >> 16) == 0)
            {
                do
                {
                    n++;
                    if (n > MaxNumberBits)
                        return false;
                }
                while (ReadBits(1) == 0);
            }
            else
            {
                // at most 15 zeros, then the one
                while ((int)Bits >= 0)
                {
                    Bits <<= 1;
                    Avail--;
                    n++;
                }

                Bits <<= 1;
                Avail--;
                Fill();
            }

            if (n > 16)
            {
                // the EA decoder reads the high n-16 bits first, then the low 16
                var high = ReadBits(n - 16);
                var low = ReadBits(16);
                result = (low | (high << 16)) + (1u << n) - 4;
            }
            else
            {
                result = ReadBits(n) + (1u << n) - 4;
            }

            return true;
        }
    }

    public static byte[] Decode(byte[] data, int start, int end, int outSize)
    {
        var r = new BitReader(data, start, end);
        var type = (int)r.ReadBits(16);
        if ((type & 0xFF) != 0xFB || (type & 0x7FFF) < 0x30FB || (type & 0x7FFF) > 0x35FB)
            return null;

        var sizeHighBits = (type & 0x8000) != 0 ? 16 : 8;
        if ((type & 0x0100) != 0)
        {
            // the EA decoder skips the optional compressed size field
            r.ReadBits(sizeHighBits);
            r.ReadBits(16);
        }

        var sizeHigh = r.ReadBits(sizeHighBits);
        var declaredSize = (sizeHigh << 16) | r.ReadBits(16);

        var clue = (byte)r.ReadBits(8);

        // number of codes per bit length, and the 16 bit left justified limit of each length
        var codeCount = new int[MaxCodeLength + 2];
        var delta = new uint[MaxCodeLength + 2];
        var limit = new uint[MaxCodeLength + 2];
        uint numChars = 0;
        ulong baseCode = 0;
        var numBits = 1;
        uint count;
        uint justified;
        do
        {
            if (numBits > MaxCodeLength)
                return null;

            baseCode <<= 1;
            delta[numBits] = (uint)(baseCode - numChars);
            if (!r.ReadNumber(out count) || count > 256 || numChars + count > 256)
                return null;

            codeCount[numBits] = (int)count;
            numChars += count;
            baseCode += count;
            justified = count != 0 ? (uint)((numBits <= 16 ? baseCode << (16 - numBits) : baseCode >> (numBits - 16)) & 0xFFFF) : 0;
            limit[numBits++] = justified;
        }
        while (count == 0 || justified != 0);

        var mostBits = numBits - 1;
        limit[mostBits] = 0xFFFFFFFF;

        // symbols in code order, stored as "skip n unused values" steps over the 256 byte values
        var codes = new byte[256];
        var used = new bool[256];
        var symbol = 255;
        for (var i = 0; i < numChars; i++)
        {
            if (!r.ReadNumber(out var skip) || skip >= 256 - i)
                return null;

            var steps = (int)skip + 1;
            while (steps != 0)
            {
                symbol = (symbol + 1) & 0xFF;
                if (!used[symbol])
                    steps--;
            }

            used[symbol] = true;
            codes[i] = (byte)symbol;
        }

        // the table of the codes of up to 12 bits, indexed by the next 12 bits: the symbol in bits 0-7, then the code length in
        // bits 8-11, or for the clue in bits 12-15; 0 for the first bits of a longer code
        var table = new ushort[1 << TableBits];
        uint first = 0;
        var next = 0;
        for (var length = 1; length <= mostBits; length++)
        {
            for (var n = codeCount[length]; n > 0; n--, next++, first++)
            {
                if (length > TableBits)
                    continue;

                var span = 1 << (TableBits - length);
                var from = (long)first << (TableBits - length);
                if (from + span > table.Length)
                    continue; // an overfull code, which a valid stream does not have

                var code = codes[next];
                table.AsSpan((int)from, span).Fill((ushort)(code | (length << (code == clue ? 12 : 8))));
            }

            first <<= 1;
        }

        // the pairs: for the same 12 bits, the first symbol in bits 0-7, a second one in bits 8-15 when both codes fit, their
        // bits in 16-19 and the number of symbols in 20-21; 0 where the first code is the clue or longer
        var pairs = end - start >= PairPayload ? new uint[1 << TableBits] : Array.Empty<uint>();
        for (var at = 0; at < pairs.Length; at++)
        {
            var e1 = table[at];
            var l1 = (e1 >> 8) & 0xF;
            if (l1 == 0)
                continue;

            var e2 = table[(at << l1) & ((1 << TableBits) - 1)];
            var l2 = (e2 >> 8) & 0xF;
            pairs[at] = l2 != 0 && l1 + l2 <= TableBits
                ? (byte)e1 | ((uint)(byte)e2 << 8) | ((uint)(l1 + l2) << 16) | (2u << 20)
                : (byte)e1 | ((uint)l1 << 16) | (1u << 20);
        }

        var o = new byte[outSize];
        var op = 0;

        while (true)
        {
            op = DecodePlain(data, o, op, table, pairs, ref r);
            if (op >= o.Length)
                break;

            // the clue, a code longer than the table, or any code near the end of the data
            r.Fill();
            if (r.Overrun)
                return null;

            var e = table[r.Bits >> (32 - TableBits)];
            int shift;
            if (e != 0)
            {
                shift = (e >> 8) & 0xF;
                if (shift == 0)
                    shift = e >> 12;
            }
            else
            {
                var peek = r.Bits >> 16;
                shift = TableBits;
                do
                {
                    shift++;
                    if (shift > mostBits)
                        return null;
                }
                while (peek >= limit[shift]);
            }

            var index = (r.Bits >> (32 - shift)) - delta[shift];
            r.Bits <<= shift;
            r.Avail -= shift;
            r.Fill();
            if (index >= numChars)
                return null;

            var symbolByte = codes[index];
            if (symbolByte != clue)
            {
                o[op++] = symbolByte;
            }
            else
            {
                if (!r.ReadNumber(out var run) || run > int.MaxValue)
                    return null;

                if (run > 0)
                {
                    var repeated = op > 0 ? o[op - 1] : (byte)0;
                    var fill = (int)Math.Min(run, (uint)(outSize - op));
                    o.AsSpan(op, fill).Fill(repeated);
                    op += fill;
                }
                else
                {
                    if (r.ReadBits(1) != 0)
                        break; // the end

                    o[op++] = (byte)r.ReadBits(8);
                }
            }
        }

        if (op < outSize || r.Overrun)
            return null;

        ApplyFilter(o, type & 0x7EFF, (int)Math.Min(declaredSize, (uint)outSize));
        return o;
    }

    // decodes the symbols with codes in the table and the runs, until an escape, the end, a code longer than the table, the end
    // of the output or the last 4 bytes of the data. Each step loads the 32 bits at the bit position, which hold at least 25
    // bits of the stream, enough for two codes. Its own method with few values, so that they stay in registers even in a 32
    // bit program. The bits are counted from a byte "first": the start of the array, or in an array of more than 256 MB,
    // where a bit position from its start no longer fits in an int (and a wrapped one would make the unchecked loads read
    // outside the array), the byte where this call starts. So the arithmetic stays 32-bit, which keeps 32 bit programs fast
    private static int DecodePlain(byte[] data, byte[] o, int op, ushort[] table, uint[] pairs, ref BitReader r)
    {
        ref var entries = ref MemoryMarshal.GetArrayDataReference(table);
        ref var pairEntries = ref MemoryMarshal.GetArrayDataReference(pairs);
        var withPairs = pairs.Length != 0;

        int first, bit;
        if (data.Length <= MaxPlainBytes)
        {
            first = 0;
            bit = r.Pos * 8 - r.Avail;
        }
        else
        {
            var position = (long)r.Pos * 8 - r.Avail;
            first = (int)(position >> 3);
            bit = (int)(position & 7);
        }

        // a damaged stream may have read up to the end of the array already; the checked reader then does the rest
        var left = data.Length - 4 - first - (bit >> 3);
        if (left < 0)
            return op;

        ref var source = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(data), first);

        // a 4 byte load from below this bit stays inside the array; at most MaxPlainBytes from first, so that it fits in an
        // int (a block holds at most 64 MB, so a valid stream never reaches that, and the checked reader takes over if one does)
        var safe = Math.Min(data.Length - 4 - first, MaxPlainBytes) * 8;
        var end = o.Length;

        while (op < end && bit < safe)
        {
            var word = Load(ref source, bit);

            // two lookups of up to two symbols each from the same load, while 4 bytes of output are left
            var pair = withPairs ? Unsafe.Add(ref pairEntries, (int)(word >> (32 - TableBits))) : 0;
            if (pair != 0 && op < end - 4)
            {
                o[op] = (byte)pair;
                o[op + 1] = (byte)(pair >> 8);
                op += (int)(pair >> 20);
                var used = (int)(pair >> 16) & 0xF;
                bit += used;

                pair = Unsafe.Add(ref pairEntries, (int)((word << used) >> (32 - TableBits)));
                if (pair != 0)
                {
                    o[op] = (byte)pair;
                    o[op + 1] = (byte)(pair >> 8);
                    op += (int)(pair >> 20);
                    bit += (int)(pair >> 16) & 0xF;
                }

                continue;
            }

            // the index is the top 12 bits, so it is always inside the table
            var e = Unsafe.Add(ref entries, (int)(word >> (32 - TableBits)));
            var length = (e >> 8) & 0xF;
            if (length != 0)
            {
                o[op++] = (byte)e;
                bit += length;
                if (op >= end)
                    break;

                // a second code from the same load, unless it is the clue or a longer code
                e = Unsafe.Add(ref entries, (int)((word << length) >> (32 - TableBits)));
                length = (e >> 8) & 0xF;
                if (length != 0)
                {
                    o[op++] = (byte)e;
                    bit += length;
                }

                continue;
            }

            // the clue: a run is the number after it; zero (an escape or the end) and long numbers go to the slow path
            var clueLength = e >> 12;
            var at = bit + clueLength;
            if (clueLength == 0 || at >= safe)
                break;

            var number = Load(ref source, at);
            int run, numberBits;
            if ((int)number < 0)
            {
                run = (int)(number >> 29) - 4;
                numberBits = 3;
            }
            else
            {
                var zeros = BitOperations.LeadingZeroCount(number);
                if (zeros > 11)
                    break;

                var n = zeros + 2;
                run = (int)((number << (zeros + 1)) >> (32 - n)) + (1 << n) - 4;
                numberBits = 2 * zeros + 3;
            }

            if (run == 0)
                break;

            var repeated = op > 0 ? o[op - 1] : (byte)0;
            if (run > end - op)
                run = end - op;

            if (run <= 16)
            {
                for (var k = 0; k < run; k++)
                    o[op + k] = repeated;
            }
            else
            {
                o.AsSpan(op, run).Fill(repeated);
            }

            op += run;
            bit = at + numberBits;
        }

        r.Seek(first, bit);
        return op;
    }

    // the 32 bits of the stream from the given bit, big-endian; the bit counts from source
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Load(ref byte source, int bit)
    {
        var word = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref source, bit >> 3));
        if (BitConverter.IsLittleEndian)
            word = BinaryPrimitives.ReverseEndianness(word);
        return word << (bit & 7);
    }

    private static void ApplyFilter(byte[] o, int filter, int length)
    {
        if (filter == 0x32FB)
        {
            byte sum = 0;
            for (var i = 0; i < length; i++)
                o[i] = sum += o[i];
        }
        else if (filter == 0x34FB)
        {
            byte first = 0, second = 0;
            for (var i = 0; i < length; i++)
            {
                first += o[i];
                second += first;
                o[i] = second;
            }
        }
    }
}
