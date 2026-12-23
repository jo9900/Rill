using Rill.Core.Engine;

namespace Rill.Core.Tests;

internal sealed class FakeBackend : IAudioBackend
{
    public static readonly AudioDevice Speakers = new("speakers", "Speakers (Realtek)", "Realtek", DeviceFlow.Render, true);
    public static readonly AudioDevice Microphone = new("mic", "Microphone (Realtek)", "Realtek", DeviceFlow.Capture, true);
    public static readonly AudioDevice CableIn = new("cable-in", "CABLE Input (VB-Audio Virtual Cable)", "VB-Audio Virtual Cable", DeviceFlow.Render, false);
    public static readonly AudioDevice CableIn16 = CableIn with { Id = "cable-in-16", Name = "CABLE In 16 Ch (VB-Audio Virtual Cable)" };
    public static readonly AudioDevice CableOut = CableIn with { Id = "cable-out", Name = "CABLE Output (VB-Audio Virtual Cable)", Flow = DeviceFlow.Capture };

    public List<AudioDevice> Devices { get; } = [Speakers, Microphone, CableIn16, CableIn, CableOut];
    public List<(string Executable, int Id)> Processes { get; } = [];
    public Dictionary<string, FakeStream> Open { get; } = [];
    public Dictionary<string, AudioFault> Refuse { get; } = [];
    public List<AudioApp> Apps { get; } = [];
    public bool RefuseDefaults { get; set; }
    public int Attempts { get; private set; }

    public event Action? DevicesChanged;

    public void RaiseDevicesChanged() => DevicesChanged?.Invoke();

    public IReadOnlyList<AudioDevice> GetDevices() => [.. Devices];
    public IReadOnlyList<AudioApp> GetApps() => Apps;

    public ILookup<string, int> FindRootProcesses(IReadOnlySet<string> executables) =>
        Processes.Where(process => executables.Contains(process.Executable))
            .ToLookup(process => process.Executable, process => process.Id, StringComparer.OrdinalIgnoreCase);

    public void SetDefaultDevice(string deviceId)
    {
        if (RefuseDefaults) throw new AudioBackendException(AudioFault.Unsupported, deviceId);
        AudioDevice chosen = Devices.First(device => device.Id == deviceId);
        for (int i = 0; i < Devices.Count; i++)
        {
            if (Devices[i].Flow == chosen.Flow) Devices[i] = Devices[i] with { IsDefault = Devices[i].Id == deviceId };
        }
        RaiseDevicesChanged();
    }

    public IAudioStream CaptureProcess(int processId, CaptureSink sink) => Start($"process {processId}", sink, null);
    public IAudioStream CaptureSystem(CaptureSink sink) => Start("system", sink, null);
    public IAudioStream CaptureDevice(string deviceId, CaptureSink sink) => Start(deviceId, sink, null);
    public IAudioStream Render(string deviceId, RenderSource source) => Start(deviceId, null, source);
    public void Dispose() { }

    private FakeStream Start(string key, CaptureSink? sink, RenderSource? source)
    {
        Attempts++;
        if (Refuse.TryGetValue(key, out AudioFault fault)) throw new AudioBackendException(fault, key);
        var stream = new FakeStream(sink, source, () => Open.Remove(key));
        Open.Add(key, stream);
        return stream;
    }
}

internal sealed class FakeStream(CaptureSink? sink, RenderSource? source, Action closed) : IAudioStream
{
    public AudioFault Fault { get; set; }
    public long Glitches => 0;
    public void Deliver(float value) => sink!(Enumerable.Repeat(value, 960).ToArray());

    public float[] Pull()
    {
        var block = new float[960];
        source!(block);
        return block;
    }

    public void Dispose() => closed();
}

internal sealed class FakeTime : TimeProvider
{
    private long _ticks = 1;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _ticks;
    public void Advance(double seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;
}
