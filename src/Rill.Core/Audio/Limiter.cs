namespace Rill.Core.Audio;

/// <summary>
/// Keeps the sum of several loud sources below full scale. Turns down at once
/// and recovers slowly, so a mix that clips gets quieter instead of harsh.
/// </summary>
public sealed class Limiter
{
    public const float Ceiling = 0.97f;

    private static readonly float Recovery =
        1f - MathF.Exp(-1f / (AudioFormat.SampleRate * 0.15f));

    private float _gain = 1;

    public void Process(Span<float> interleaved)
    {
        for (int i = 0; i + 1 < interleaved.Length; i += AudioFormat.Channels)
        {
            _gain += (1 - _gain) * Recovery;
            float peak = Math.Max(Math.Abs(interleaved[i]), Math.Abs(interleaved[i + 1]));
            if (peak * _gain > Ceiling) _gain = Ceiling / peak;
            interleaved[i] *= _gain;
            interleaved[i + 1] *= _gain;
        }
    }
}
