namespace Rill.Core.Audio;

/// <summary>
/// A gain that any thread may set and that glides to its new value over
/// 20 ms, so that volume and mute changes do not click.
/// </summary>
public sealed class SmoothedGain(float initial)
{
    private const float MaxStepPerFrame = 1f / (AudioFormat.SampleRate * 0.02f);

    private float _target = initial;
    private float _current = initial;

    public float Target
    {
        get => Volatile.Read(ref _target);
        set => Volatile.Write(ref _target, value);
    }

    /// <summary>Audio thread only.</summary>
    public void Apply(Span<float> interleaved)
    {
        float target = Target;
        for (int i = 0; i + 1 < interleaved.Length; i += AudioFormat.Channels)
        {
            _current += Math.Clamp(target - _current, -MaxStepPerFrame, MaxStepPerFrame);
            interleaved[i] *= _current;
            interleaved[i + 1] *= _current;
        }
    }
}
