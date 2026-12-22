namespace Rill.Core.Audio;

/// <summary>One source in the mix. It may be fed by several streams, such as two windows of one app.</summary>
public sealed class MixChannel
{
    private DriftBuffer[] _inputs = [];

    public SmoothedGain Gain { get; } = new(0);
    public LevelMeter Meter { get; } = new();

    public void SetInputs(IEnumerable<DriftBuffer> inputs) => Volatile.Write(ref _inputs, [.. inputs]);

    /// <summary>Audio thread. Adds this source to the mix.</summary>
    internal void AddTo(Span<float> mix, Span<float> own, Span<float> scratch)
    {
        own.Clear();
        foreach (DriftBuffer input in Volatile.Read(ref _inputs))
        {
            input.Read(scratch);
            for (int i = 0; i < own.Length; i++) own[i] += scratch[i];
        }
        Gain.Apply(own);
        Meter.Observe(own);
        for (int i = 0; i < mix.Length; i++) mix[i] += own[i];
    }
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
    private DriftBuffer? _monitor;

    public SmoothedGain Gain { get; } = new(1);
    public LevelMeter Meter { get; } = new();

    public void SetChannels(IEnumerable<MixChannel> channels) => Volatile.Write(ref _channels, [.. channels]);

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
        Gain.Apply(output);
        _limiter.Process(output);
        Meter.Observe(output);
        Volatile.Read(ref _monitor)?.Write(output);
    }
}
