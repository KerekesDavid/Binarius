using System;
using System.Runtime.CompilerServices;

namespace Footman;

/// <summary>The copies of the LZ decoders: a loop for short ones, block copies for long ones.</summary>
internal static class Copy
{
    // copies up to this long are faster as a loop than as a call
    private const int Short = 16;

    /// <summary>Repeats <paramref name="length"/> bytes from <paramref name="distance"/> back, which may overlap the output.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Back(byte[] o, ref int op, int distance, int length)
    {
        var from = op - distance;
        if (length <= Short)
        {
            for (var i = 0; i < length; i++)
                o[op + i] = o[from + i];
            op += length;
            return;
        }

        // the bytes from 'from' repeat with a period of the distance, so each copy can take all that is written so far
        while (length > 0)
        {
            var chunk = Math.Min(op - from, length);
            Buffer.BlockCopy(o, from, o, op, chunk);
            op += chunk;
            length -= chunk;
        }
    }

    /// <summary>Copies <paramref name="length"/> literal bytes from the compressed data.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Literals(byte[] d, int pos, byte[] o, ref int op, int length)
    {
        if (length <= Short)
        {
            for (var i = 0; i < length; i++)
                o[op + i] = d[pos + i];
        }
        else
        {
            Buffer.BlockCopy(d, pos, o, op, length);
        }

        op += length;
    }
}
