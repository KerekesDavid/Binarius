using System;
using System.Buffers.Binary;

namespace Footman;

/// <summary>
/// The 16 byte header of a compressed block: tag, version, header size, flags, uncompressed size @8, compressed size @12.
/// The compressed size includes the header in JDLZ/COMP blocks and excludes it in HUFF/RFPK/RAWW blocks.
/// </summary>
public readonly struct LzHeader
{
    public const int Size = 16;

    public LzHeader(string magic, byte version, byte headerSize, ushort flags, int uncompressedSize, int compressedSize)
    {
        Magic = magic;
        Version = version;
        HeaderSize = headerSize;
        Flags = flags;
        UncompressedSize = uncompressedSize;
        CompressedSize = compressedSize;
    }

    public string Magic { get; }
    public byte Version { get; }
    public byte HeaderSize { get; }
    public ushort Flags { get; }
    public int UncompressedSize { get; }
    public int CompressedSize { get; }

    /// <summary>Number of bytes after the 16 byte header; negative (-1 for a JDLZ/COMP size below the header) when the header is corrupt.</summary>
    public int PayloadLength => Magic is "JDLZ" or "COMP" ? (CompressedSize < Size ? -1 : CompressedSize - Size) : CompressedSize;

    /// <summary>Reads a header whose magic is one of JDLZ, COMP, RAWW, HUFF or RFPK; the sizes are not validated.</summary>
    public static bool TryRead(byte[] data, int offset, out LzHeader header)
    {
        header = default;
        if (data == null || offset < 0 || offset > data.Length - Size)
            return false;

        var magic = ReadMagic(data, offset);
        if (magic == null)
            return false;

        header = new LzHeader(magic, data[offset + 4], data[offset + 5], BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 6)),
            BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 8)), BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 12)));
        return true;
    }

    private static string ReadMagic(byte[] data, int offset)
    {
        var a = data[offset];
        var b = data[offset + 1];
        var c = data[offset + 2];
        var d = data[offset + 3];
        if (a == 'J' && b == 'D' && c == 'L' && d == 'Z') return "JDLZ";
        if (a == 'C' && b == 'O' && c == 'M' && d == 'P') return "COMP";
        if (a == 'R' && b == 'A' && c == 'W' && d == 'W') return "RAWW";
        if (a == 'H' && b == 'U' && c == 'F' && d == 'F') return "HUFF";
        if (a == 'R' && b == 'F' && c == 'P' && d == 'K') return "RFPK";
        return null;
    }
}
