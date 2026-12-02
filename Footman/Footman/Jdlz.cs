using System;

namespace Footman;

/// <summary>JDLZ: two interleaved flag bytes; a set bit in the first flag byte is a copy, the second one picks the copy encoding.</summary>
internal static class Jdlz
{
    // a near copy: distance 1..16, length 3..4098; a far copy: distance 17..2064, length 3..34
    private const int MinMatch = 3;
    private const int NearDistance = 16;
    private const int NearMaxLength = 4098;
    private const int FarDistance = 2064;
    private const int FarMaxLength = 34;

    private const int HashBits = 15;
    private const int ChainDepth = 1024; // candidates looked at; the whole window gains 0.01%
    private const int Window = 4096; // a power of two above FarDistance, the size of the chain ring

    public static byte[] Decode(byte[] d, int pos, int end, int outSize)
    {
        var o = new byte[outSize];
        var op = 0;
        uint flags1 = 1, flags2 = 1;

        while (pos < end && op < outSize)
        {
            if (flags1 == 1)
                flags1 = d[pos++] | 0x100u;

            if (flags2 == 1)
            {
                if (pos >= end)
                    return null;
                flags2 = d[pos++] | 0x100u;
            }

            if ((flags1 & 1) == 1)
            {
                if (pos + 1 >= end)
                    return null;

                int a = d[pos], b = d[pos + 1];
                pos += 2;

                int distance, length;
                if ((flags2 & 1) == 1)
                {
                    distance = (a & 0x0F) + 1;
                    length = (b | ((a & 0xF0) << 4)) + 3;
                }
                else
                {
                    distance = (b | ((a & 0xE0) << 3)) + 17;
                    length = (a & 0x1F) + 3;
                }

                if (op - distance < 0)
                    return null;

                if (length > outSize - op)
                    length = outSize - op;

                Copy.Back(o, ref op, distance, length);

                flags2 >>= 1;
            }
            else
            {
                if (pos >= end)
                    return null;
                o[op++] = d[pos++];
            }

            flags1 >>= 1;
        }

        return op == outSize ? o : null;
    }

    /// <summary>
    /// Compresses into a JDLZ block. Like the games' JLZCompress it searches a hash chain over the window, but it checks the
    /// near copies at every distance, and takes a copy one byte later when that one is longer (lazy matching).
    /// </summary>
    public static byte[] Encode(ReadOnlySpan<byte> src)
    {
        var n = src.Length;
        var w = new TokenWriter(new byte[LzHeader.Size + n + n / 8 + 4]);
        var finder = new MatchFinder(src);

        var i = 0;
        var (length, distance) = finder.Find(0);
        while (i < n)
        {
            // a copy that starts one byte later and is longer wins over this one
            if (length >= MinMatch && i + 1 < n)
            {
                var (next, nextDistance) = finder.Find(i + 1);
                if (next > length)
                {
                    w.Literal(src[i++]);
                    (length, distance) = (next, nextDistance);
                    continue;
                }
            }

            if (length >= MinMatch)
            {
                w.Copy(length, distance);
                i += length;
            }
            else
            {
                w.Literal(src[i++]);
            }

            if (i < n)
                (length, distance) = finder.Find(i);
        }

        return w.Finish(n);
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
            _chain = new int[Window];
            _inserted = 0;
        }

        // the longest copy for the bytes at i: a near one (distance up to 16) is checked at every distance, a far one is
        // looked up in the hash chain; positions before i are added to the chain first
        public (int Length, int Distance) Find(int i)
        {
            var src = _src;
            var n = src.Length;
            for (; _inserted < i; _inserted++)
            {
                if (_inserted + MinMatch <= n)
                {
                    var h = Hash(src, _inserted);
                    _chain[_inserted & (Window - 1)] = _head[h];
                    _head[h] = _inserted;
                }
            }

            var left = n - i;
            if (left < MinMatch)
                return (0, 0);

            var length = 0;
            var distance = 0;
            var maxNear = Math.Min(NearMaxLength, left);
            var first = src[i];
            for (var d = Math.Min(NearDistance, i); d >= 1; d--)
            {
                if (src[i - d] != first || (length > 0 && src[i - d + length] != src[i + length]))
                    continue;

                var l = MatchLength(src, i - d, i, maxNear);
                if (l > length || (l == length && d < distance))
                {
                    length = l;
                    distance = d;
                    if (l >= maxNear)
                        return (length, distance);
                }
            }

            var maxFar = Math.Min(FarMaxLength, left);
            if (length < maxFar)
            {
                var candidate = _head[Hash(src, i)];
                for (var depth = 0; candidate >= 0 && depth < ChainDepth; depth++)
                {
                    var back = i - candidate;
                    if (back > FarDistance)
                        break;

                    if (back > NearDistance && src[candidate + length] == src[i + length])
                    {
                        var l = MatchLength(src, candidate, i, maxFar);
                        if (l > length)
                        {
                            length = l;
                            distance = back;
                            if (l >= maxFar)
                                break;
                        }
                    }

                    candidate = _chain[candidate & (Window - 1)];
                }
            }

            return length >= MinMatch ? (length, distance) : (0, 0);
        }
    }

    // the tokens, with the flag bytes taking the next free byte when the last one is full, like the games' encoder
    private struct TokenWriter
    {
        private readonly byte[] _o;
        private int _op, _flagPos1, _flagPos2, _flags1, _count1, _flags2, _count2;

        public TokenWriter(byte[] o)
        {
            _o = o;
            _flagPos1 = LzHeader.Size;
            _flagPos2 = LzHeader.Size + 1;
            _op = LzHeader.Size + 2;
            _flags1 = _count1 = _flags2 = _count2 = 0;
        }

        public void Literal(byte b)
        {
            _o[_op++] = b;
            _count1++;
            Flush();
        }

        public void Copy(int length, int distance)
        {
            _flags1 |= 1 << _count1++;
            if (distance <= NearDistance)
            {
                _o[_op++] = (byte)((((length - 3) >> 4) & 0xF0) | (distance - 1));
                _o[_op++] = (byte)(length - 3);
                _flags2 |= 1 << _count2;
            }
            else
            {
                var offset = distance - 17;
                _o[_op++] = (byte)(((offset >> 3) & 0xE0) | (length - 3));
                _o[_op++] = (byte)offset;
            }

            _count2++;
            Flush();
        }

        private void Flush()
        {
            if (_count1 == 8)
            {
                _o[_flagPos1] = (byte)_flags1;
                _flagPos1 = _op++;
                _flags1 = _count1 = 0;
            }

            if (_count2 == 8)
            {
                _o[_flagPos2] = (byte)_flags2;
                _flagPos2 = _op++;
                _flags2 = _count2 = 0;
            }
        }

        public byte[] Finish(int uncompressedSize)
        {
            _o[_flagPos1] = (byte)_flags1;
            _o[_flagPos2] = (byte)_flags2;
            Compressor.WriteHeader(_o, (uint)CompressionType.JDLZ, 2, uncompressedSize, _op);
            var block = _o;
            Array.Resize(ref block, _op);
            return block;
        }
    }

    private static int Hash(ReadOnlySpan<byte> s, int i) => (int)((uint)((s[i] << 16) | (s[i + 1] << 8) | s[i + 2]) * 2654435761u >> (32 - HashBits));

    // how many bytes from b repeat those from a (a < b), up to max
    internal static int MatchLength(ReadOnlySpan<byte> s, int a, int b, int max)
    {
        var l = 0;
        while (l + 8 <= max && BitConverter.ToUInt64(s.Slice(a + l, 8)) == BitConverter.ToUInt64(s.Slice(b + l, 8)))
            l += 8;
        while (l < max && s[a + l] == s[b + l])
            l++;
        return l;
    }
}
