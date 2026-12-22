namespace Rill.Core.Audio;

/// <summary>
/// Every stream in Rill is 48 kHz stereo float. Windows converts to and from
/// whatever format a device really runs at.
/// </summary>
public static class AudioFormat
{
    public const int SampleRate = 48_000;
    public const int Channels = 2;

    /// <summary>The usual shared-mode period, 10 ms.</summary>
    public const int PeriodFrames = SampleRate / 100;
}
