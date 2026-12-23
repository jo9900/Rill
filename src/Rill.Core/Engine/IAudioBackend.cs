namespace Rill.Core.Engine;

public enum DeviceFlow
{
    Render,
    Capture,
}

/// <param name="Id">The id Windows gives the device; it survives reboots.</param>
/// <param name="Name">The full name that other apps show.</param>
/// <param name="Adapter">The driver's name, which stays when the user renames the device.</param>
public sealed record AudioDevice(string Id, string Name, string Adapter, DeviceFlow Flow, bool IsDefault)
{
    public bool IsVirtualCable =>
        Adapter.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
        && Adapter.Contains("Cable", StringComparison.OrdinalIgnoreCase);
}

/// <summary>An app the user can pick as a source.</summary>
/// <param name="Executable">File name such as "chrome.exe".</param>
/// <param name="IconPng">The app's icon, or null.</param>
public sealed record AudioApp(string Executable, string Name, bool IsPlaying, byte[]? IconPng);

public enum AudioFault
{
    None,
    AccessDenied,
    DeviceBusy,
    DeviceLost,
    Unsupported,
    Other,
}

public sealed class AudioBackendException(AudioFault fault, string message) : Exception(message)
{
    public AudioFault Fault { get; } = fault;
}

public delegate void CaptureSink(ReadOnlySpan<float> interleaved);

public delegate void RenderSource(Span<float> interleaved);

/// <summary>A running stream. Disposing stops it and waits for its thread.</summary>
public interface IAudioStream : IDisposable
{
    /// <summary>Set once the stream has stopped by itself, for example because its device was unplugged.</summary>
    AudioFault Fault { get; }

    /// <summary>How often audio was lost because this stream's thread came too late.</summary>
    long Glitches { get; }
}

/// <summary>What the engine needs from the operating system. Streams are 48 kHz stereo float.</summary>
public interface IAudioBackend : IDisposable
{
    event Action? DevicesChanged;

    IReadOnlyList<AudioDevice> GetDevices();

    IReadOnlyList<AudioApp> GetApps();

    /// <summary>
    /// For each executable name, the processes to listen to so that all of
    /// the app is heard once: where it was started, and wherever further
    /// down it plays sound.
    /// </summary>
    ILookup<string, int> FindAppProcesses(IReadOnlySet<string> executables);

    /// <summary>
    /// Makes a device the one Windows uses for playing or recording. Calls
    /// keep their own default unless that is a virtual cable too.
    /// </summary>
    void SetDefaultDevice(string deviceId);

    IAudioStream CaptureProcess(int processId, CaptureSink sink);

    IAudioStream CaptureSystem(CaptureSink sink);

    IAudioStream CaptureDevice(string deviceId, CaptureSink sink);

    IAudioStream Render(string deviceId, RenderSource source);
}
