using System;

namespace Footman;

/// <summary>
/// What the read of one file may still decompress. Blocks can hold other blocks, so a small file could otherwise be made to
/// expand into gigabytes.
/// </summary>
public sealed class DecompressionBudget
{
    private long _remaining;

    /// <summary>Starts the budget of reading a file of the given length.</summary>
    public DecompressionBudget(long fileLength)
    {
        _remaining = Math.Min(Math.Max(Limits.MinDecompressed, fileLength * Limits.DecompressedPerFileByte), Limits.MaxDecompressed);
    }

    /// <summary>Takes bytes from the budget; false, taking nothing, when not that many are left.</summary>
    public bool TryTake(long bytes)
    {
        if (bytes > _remaining)
            return false;

        _remaining -= bytes;
        return true;
    }
}
