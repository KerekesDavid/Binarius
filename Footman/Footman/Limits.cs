namespace Footman;

/// <summary>Size limits that keep a damaged or hostile file from making decompression take unbounded memory.</summary>
public static class Limits
{
    /// <summary>Largest output a compressed block may claim (the real blocks of the games stay far below).</summary>
    public const int MaxBlockSize = 0x4000000;

    /// <summary>Output a read of one file may decompress, whatever its size.</summary>
    public const long MinDecompressed = 256L << 20;

    /// <summary>Decompressed bytes allowed per byte of the file (the measured maximum in the games' files is 85).</summary>
    public const long DecompressedPerFileByte = 256;

    /// <summary>Most a read of one file may decompress, whatever its size.</summary>
    public const long MaxDecompressed = 4L << 30;
}
