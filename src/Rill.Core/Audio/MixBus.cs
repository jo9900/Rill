namespace Rill.Core.Audio;

/// <summary>One source in the mix. It may be fed by several streams, such as two windows of one app.</summary>
public sealed class MixChannel
{
    private DriftBuffer[] _inputs = [];

    private Departures<DriftBuffer> Leaving { get; } = new();

    public SmoothedGain Gain { get; } = new(0);
    public LevelMeter Meter { get; } = new();

    /// <summary>
    /// Inputs that are no longer listed are heard for one more block while
    /// they fade, because a sound cut off mid-wave is a click.
    /// </summary>
    public void SetInputs(IEnumerable<DriftBuffer> inputs)
    {
        DriftBuffer[] next = [.. inputs];
        DriftBuffer[] gone = [.. Volatile.Read(ref _inputs).Except(next)];
        Volatile.Write(ref _inputs, next);
        if (gone.Length > 0) Leaving.Add(gone);
    }

    /// <summary>Audio thread. Adds this source to the mix.</summary>
    internal void AddTo(Span<float> mix, Span<float> own, Span<float> scratch)
    {
        own.Clear();
        foreach (DriftBuffer input in Volatile.Read(ref _inputs))
        {
            input.Read(scratch);
            for (int i = 0; i < own.Length; i++) own[i] += scratch[i];
        }
        foreach (DriftBuffer input in Leaving.Take())
        {
            input.ReadFading(scratch);
            for (int i = 0; i < own.Length; i++) own[i] += scratch[i];
        }
        Gain.Apply(own);
        Meter.Observe(own);
        for (int i = 0; i < mix.Length; i++) mix[i] += own[i];
    }

    /// <summary>Audio thread. Adds this source one last time, fading to nothing.</summary>
    internal void FadeInto(Span<float> mix, Span<float> own, Span<float> scratch)
    {
        own.Clear();
        foreach (DriftBuffer input in Volatile.Read(ref _inputs).Concat(Leaving.Take()))
        {
            input.ReadFading(scratch);
            for (int i = 0; i < own.Length; i++) own[i] += scratch[i];
        }
        Gain.Apply(own);
        for (int i = 0; i < mix.Length; i++) mix[i] += own[i];
    }
}

/// <summary>
/// Things handed from the control thread to the audio thread for one last
/// block. Leaving is rare, so the small allocation it costs does not matter.
/// </summary>
internal sealed class Departures<T> where T : class
{
    private T[] _items = [];

    public void Add(T[] items)
    {
        T[] seen;
        do
        {
            seen = Volatile.Read(ref _items);
        }
        while (Interlocked.CompareExchange(ref _items, [.. seen, .. items], seen) != seen);
    }

    /// <summary>Audio thread. Empty almost always, and then nothing is allocated.</summary>
    public T[] Take() => Volatile.Read(ref _items).Length == 0 ? [] : Interlocked.Exchange(ref _items, []);
}

/// <summary>
/// Mixes all sources at the pace of the virtual cable's render thread. Nothing
/// here allocates or locks while audio is running.
/// </summary>
public sealed class MixBus
{
    private const int ChunkFrames = 1024;

    private readonly float[] _own = new float[ChunkFrames * AudioFormat.Channels];
    private readonly float[] _scratch = new float[ChunkFrames * AudioFormat.Channels];
    private readonly Limiter _limiter = new();
    private MixChannel[] _channels = [];
    private readonly Departures<MixChannel> _leaving = new();
    private DriftBuffer? _monitor;

    public SmoothedGain Gain { get; } = new(1);
    public LevelMeter Meter { get; } = new();

    /// <summary>A source taken out of the mix fades over one more block.</summary>
    public void SetChannels(IEnumerable<MixChannel> channels)
    {
        MixChannel[] next = [.. channels];
        MixChannel[] gone = [.. Volatile.Read(ref _channels).Except(next)];
        Volatile.Write(ref _channels, next);
        if (gone.Length > 0) _leaving.Add(gone);
    }

    /// <summary>Where to copy the finished mix for listening, or null.</summary>
    public void SetMonitor(DriftBuffer? buffer) => Volatile.Write(ref _monitor, buffer);

    /// <summary>Audio thread.</summary>
    public void Render(Span<float> output)
    {
        const int chunkSamples = ChunkFrames * AudioFormat.Channels;
        while (output.Length > chunkSamples)
        {
            RenderChunk(output[..chunkSamples]);
            output = output[chunkSamples..];
        }
        RenderChunk(output);
    }

    private void RenderChunk(Span<float> output)
    {
        output.Clear();
        foreach (MixChannel channel in Volatile.Read(ref _channels))
        {
            channel.AddTo(output, _own.AsSpan(0, output.Length), _scratch.AsSpan(0, output.Length));
        }
        foreach (MixChannel channel in _leaving.Take())
        {
            channel.FadeInto(output, _own.AsSpan(0, output.Length), _scratch.AsSpan(0, output.Length));
        }
        Gain.Apply(output);
        _limiter.Process(output);
        Meter.Observe(output);
        Volatile.Read(ref _monitor)?.Write(output);
    }
}
