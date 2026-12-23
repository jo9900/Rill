namespace Rill.Core.Settings;

public enum SourceKind
{
    /// <summary>The sound of one app, found by its executable's file name.</summary>
    App,

    /// <summary>A microphone or other input device.</summary>
    Input,

    /// <summary>Everything the computer plays, except Rill itself.</summary>
    System,
}

public sealed record SourceSettings
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required SourceKind Kind { get; init; }

    /// <summary>
    /// The executable's file name for an app, the device id for an input. Null
    /// for the system sound, and for an input that follows the Windows default.
    /// </summary>
    public string? Target { get; init; }

    public string Name { get; init; } = "";
    public int Volume { get; init; } = Loudness.Unity;
    public bool Muted { get; init; }
}

public sealed record MonitorSettings
{
    public bool Enabled { get; init; }

    /// <summary>Null follows the Windows default output.</summary>
    public string? DeviceId { get; init; }

    public int Volume { get; init; } = Loudness.Unity;
}

public sealed record RillSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public IReadOnlyList<SourceSettings> Sources { get; init; } = [];
    public int Volume { get; init; } = Loudness.Unity;
    public bool Muted { get; init; }
    public MonitorSettings Monitor { get; init; } = new();

    /// <summary>The virtual cable's output device, or null to pick the first one found.</summary>
    public string? CableId { get; init; }

    /// <summary>True once the user has put away the short explanation of how Rill works.</summary>
    public bool GuideDismissed { get; init; }

    /// <summary>A culture name, or null to follow Windows.</summary>
    public string? Language { get; init; }

    /// <summary>What a new user starts with: their default microphone.</summary>
    public static RillSettings Initial { get; } = new()
    {
        Sources = [new SourceSettings { Kind = SourceKind.Input }],
    };

    /// <summary>Brings values from an edited or damaged file back into range.</summary>
    public RillSettings Normalized() => this with
    {
        Version = CurrentVersion,
        Volume = Loudness.Clamp(Volume),
        Monitor = (Monitor ?? new()) with { Volume = Loudness.Clamp(Monitor?.Volume ?? Loudness.Unity) },
        Sources =
        [
            .. (Sources ?? [])
                .Where(source => source is not null && Enum.IsDefined(source.Kind))
                .Where(source => source.Kind != SourceKind.App || !string.IsNullOrWhiteSpace(source.Target))
                .DistinctBy(source => source.Id)
                .Select(source => source with { Name = source.Name ?? "", Volume = Loudness.Clamp(source.Volume) }),
        ],
    };
}
