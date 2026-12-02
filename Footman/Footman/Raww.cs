using System;

namespace Footman;

/// <summary>Stored (uncompressed) payload; also used by COMP blocks flagged as a plain copy.</summary>
internal static class Raww
{
    public static byte[] Decode(byte[] d, int pos, int end, int outSize)
    {
        if (end - pos < outSize)
            return null;

        var o = new byte[outSize];
        Array.Copy(d, pos, o, 0, outSize);
        return o;
    }

    // as the games' RAWCompress (Most Wanted, Carbon and Undercover) writes it: version 1, and the size at +8 and again at +12,
    // without the header. Their RAWDecompress reads only +8, so blocks with the header counted at +12 (LZCompressLib's) read too
    public static byte[] Encode(ReadOnlySpan<byte> src)
    {
        var block = new byte[LzHeader.Size + src.Length];
        Compressor.WriteHeader(block, (uint)CompressionType.RAWW, 1, src.Length, src.Length);
        src.CopyTo(block.AsSpan(LzHeader.Size));
        return block;
    }
}
