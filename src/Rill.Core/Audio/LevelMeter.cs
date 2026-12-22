namespace Rill.Core.Audio;

/// <summary>Holds the loudest sample since the last time the UI looked.</summary>
public sealed class LevelMeter
{
    private float _peak;

    /// <summary>Audio thread.</summary>
    public void Observe(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float sample in samples) peak = Math.Max(peak, Math.Abs(sample));

        float seen = Volatile.Read(ref _peak);
        while (peak > seen)
        {
            float previous = Interlocked.CompareExchange(ref _peak, peak, seen);
            if (previous == seen) return;
            seen = previous;
        }
    }

    /// <summary>UI thread. Returns the peak as linear amplitude and starts over.</summary>
    public float Take() => Interlocked.Exchange(ref _peak, 0);
}
