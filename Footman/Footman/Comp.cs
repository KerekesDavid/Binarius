namespace Footman;

/// <summary>COMP: a 16 bit flag word per 16 items; a set bit is a copy (12 bit distance, 4 bit length), a clear bit a literal.</summary>
internal static class Comp
{
    public static byte[] Decode(byte[] d, int pos, int end, int outSize)
    {
        var o = new byte[outSize];
        var op = 0;
        uint flags = 1;

        while (op < outSize)
        {
            if (flags == 1)
            {
                if (pos + 1 >= end)
                    return null;
                flags = (uint)(d[pos] | (d[pos + 1] << 8)) | 0x10000u;
                pos += 2;
            }

            if ((flags & 1) == 1)
            {
                if (pos + 1 >= end)
                    return null;

                int c0 = d[pos], c1 = d[pos + 1];
                pos += 2;

                var back = op - (c1 | ((c0 & 0xF0) << 4));
                if (back < 0)
                    return null;

                // a distance of zero reads the (still zeroed) bytes about to be written, like the original decoder
                for (var i = 0; i < (c0 & 0x0F) + 3 && op < outSize; i++)
                    o[op++] = o[back++];
            }
            else
            {
                if (pos >= end)
                    return null;
                o[op++] = d[pos++];
            }

            flags >>= 1;
        }

        return o;
    }
}
