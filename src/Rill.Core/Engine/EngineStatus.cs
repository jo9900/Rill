namespace Rill.Core.Engine;

public enum SourceState
{
    /// <summary>Being opened, or the mix is not running.</summary>
    Starting,
    Running,

    /// <summary>The app is not open, or the device is not connected. Starts by itself later.</summary>
    Waiting,

    /// <summary>The Windows default microphone is the virtual cable itself, which would loop.</summary>
    WouldLoop,
    Failed,
}

public readonly record struct SourceStatus(SourceState State, AudioFault Fault = AudioFault.None);

public enum CableState
{
    /// <summary>The engine has not looked yet.</summary>
    Unknown,
    NotInstalled,
    Running,
    Failed,
}

/// <summary>What the engine is doing. Replaced as a whole whenever something changes.</summary>
public sealed record EngineStatus
{
    public CableState Cable { get; init; }
    public AudioFault CableFault { get; init; }

    /// <summary>The cable's playback side, which Rill plays into.</summary>
    public AudioDevice? CableInput { get; init; }

    /// <summary>The cable's recording side, which other apps pick as their microphone.</summary>
    public AudioDevice? CableOutput { get; init; }

    /// <summary>True when Windows plays all sound into the cable, so the user hears nothing.</summary>
    public bool CableIsDefaultOutput { get; init; }

    /// <summary>True when Windows hands the cable to apps as the microphone, so nobody hears the user.</summary>
    public bool CableIsDefaultInput { get; init; }

    public SourceStatus Monitor { get; init; }
    public IReadOnlyDictionary<Guid, SourceStatus> Sources { get; init; } = new Dictionary<Guid, SourceStatus>();
    public IReadOnlyList<AudioDevice> Devices { get; init; } = [];
}
