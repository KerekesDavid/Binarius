using System;

namespace Footman;

/// <summary>
/// Decoders for the block compression used by NFS bundles (.lzc / compressed chunks).
/// Every entry point returns null on malformed input instead of throwing.
/// </summary>
public static class Decompressor
{
    /// <summary>True if a compressed block header (JDLZ, COMP, RAWW, HUFF or RFPK) starts at <paramref name="offset"/>.</summary>
    public static bool IsCompressed(byte[] data, int offset) => LzHeader.TryRead(data, offset, out _);

    /// <summary>Decompresses the block starting at <paramref name="offset"/>; returns null on failure.</summary>
    public static byte[] Decompress(byte[] data, int offset) => Decompress(data, offset, data?.Length ?? 0, null);

    /// <summary>
    /// Decompresses the block starting at <paramref name="offset"/>, which has to lie before <paramref name="limit"/>; the output is
    /// taken from <paramref name="budget"/> (when there is one).
    /// </summary>
    public static byte[] Decompress(byte[] data, int offset, int limit, DecompressionBudget budget)
    {
        if (data == null || limit > data.Length || offset > limit - LzHeader.Size || !LzHeader.TryRead(data, offset, out var header))
            return null;

        var outSize = header.UncompressedSize;
        if (outSize < 0 || outSize > Limits.MaxBlockSize || header.PayloadLength < 0)
            return null;

        var start = offset + LzHeader.Size;
        var end = (int)Math.Min((long)start + header.PayloadLength, limit);

        // a header that promises far more than the payload can hold is rejected before anything is allocated
        if (outSize > (end - start) * MaxRatio(header) || (budget != null && !budget.TryTake(outSize)))
            return null;

        try
        {
            return header.Magic switch
            {
                "JDLZ" => Jdlz.Decode(data, start, end, outSize),
                "COMP" => header.Flags == 1 ? Raww.Decode(data, start, end, outSize) : Comp.Decode(data, start, end, outSize),
                "RAWW" => Raww.Decode(data, start, end, outSize),
                "HUFF" => Huff.Decode(data, start, end, outSize),
                "RFPK" => RefPack.Decode(data, start, end, outSize),
                _ => null
            };
        }
        catch (Exception ex) when (ReadFailure.Is(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Most bytes a payload byte can expand to. JDLZ (a 2 byte copy of up to 4098), COMP (18 per 2 bytes) and RefPack (1028 per 4)
    /// have a hard limit; HUFF has none, the largest seen in the games' files is 6831 (a block filled with one value).
    /// </summary>
    private static long MaxRatio(LzHeader header) => header.Magic switch
    {
        "RAWW" => 1,
        "COMP" => header.Flags == 1 ? 1 : 9,
        "JDLZ" => 2050,
        "RFPK" => 260,
        _ => 16384
    };
}
