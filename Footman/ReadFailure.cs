using System;
using System.IO;
using System.Security;

namespace Footman;

/// <summary>
/// The last resort of every public entry point: the decoders check their bounds first, and what still slips through on a
/// damaged or huge block is caught with <c>catch (Exception ex) when (ReadFailure.Is(ex))</c> instead of crashing the caller.
/// </summary>
internal static class ReadFailure
{
    public static bool Is(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException
        or ArgumentException or IndexOutOfRangeException or InvalidOperationException or OverflowException or OutOfMemoryException;
}
