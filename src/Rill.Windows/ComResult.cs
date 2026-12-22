using Rill.Core.Engine;

namespace Rill.Windows;

internal static class ComResult
{
    /// <summary>Throws when a Core Audio call failed.</summary>
    public static void Check(int result, string call)
    {
        if (result < 0) throw new AudioBackendException(ToFault(result), $"{call} failed with 0x{result:X8}");
    }

    private static AudioFault ToFault(int result) => unchecked((uint)result) switch
    {
        0x80070005 => AudioFault.AccessDenied,
        0x8889000A or 0x88890017 => AudioFault.DeviceBusy,
        // Invalidated, service not running, resources invalidated, not found.
        0x88890004 or 0x88890010 or 0x88890026 or 0x80070490 => AudioFault.DeviceLost,
        0x88890008 or 0x80004001 or 0x80004002 => AudioFault.Unsupported,
        _ => AudioFault.Other,
    };
}
