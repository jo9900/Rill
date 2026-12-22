namespace Rill.Core.Settings;

/// <summary>Volume as people read it: 0 to 150 percent, where 100 leaves the sound unchanged.</summary>
public static class Loudness
{
    public const int Unity = 100;
    public const int Max = 150;

    public static int Clamp(int percent) => Math.Clamp(percent, 0, Max);

    /// <summary>Squared, so the slider's lower half stays useful to the ear.</summary>
    public static float ToGain(int percent)
    {
        float fraction = Clamp(percent) / (float)Unity;
        return fraction * fraction;
    }

    /// <summary>Position on a meter from 0 to 1, over a range of 60 dB.</summary>
    public static double ToMeter(float amplitude) =>
        amplitude <= 0.001f ? 0 : Math.Clamp(1 + 20 * Math.Log10(amplitude) / 60, 0, 1);
}
