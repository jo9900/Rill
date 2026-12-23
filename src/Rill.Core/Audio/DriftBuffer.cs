using System.Numerics;

namespace Rill.Core.Audio;

/// <summary>
/// Carries audio between two threads that run on different device clocks. One
/// thread writes at the capture device's pace and another reads at the output
/// device's pace.
/// </summary>
/// <remarks>
/// The reader nudges its resampling ratio by up to half a percent to hold the
/// amount of buffered audio at a target, so clocks that drift apart never run
/// the buffer dry or full. Ported from Auvra.
/// </remarks>
public sealed class DriftBuffer
{
    /// <summary>Frames the filter reads beyond the ones a block consumes.</summary>
    public const int Taps = 32;

    /// <summary>How long sound takes to come up after a start or a break: 5 ms at 48 kHz.</summary>
    public const int FadeFrames = 240;

    private const int Phases = 512;
    private const double MaxCorrection = 0.005;
    private const double ProportionalGain = 0.004;
    // Small next to the proportional gain, so the loop settles without
    // overshooting and running the buffer dry.
    private const double IntegralGain = 0.000002;
    private const double FillSmoothing = 0.05;
    // Beyond this many times the target the buffer is flooded rather than
    // drifting, and the reader jumps back to the target.
    private const int ResyncFactor = 3;
    // Threads wake late when the computer is busy. Too little allowance and
    // the buffer runs dry, which is heard; more only adds delay.
    private const double WakeAllowanceSeconds = 0.008;

    private static readonly float[] Filter = BuildFilter(0.95);

    private readonly int _channels;
    private readonly int _targetFill;
    private readonly int _capacity;
    private readonly float[] _ring;

    private long _writeIndex;
    private long _readIndex;

    // Reader-thread state.
    private static long s_breaks;

    // Writer-thread state.
    private int _riseLeft = FadeFrames;

    private bool _primed;
    private int _fadeLeft;
    private double _position;
    private double _smoothedFill;
    private double _integral;

    /// <param name="channels">Interleaved channels per frame.</param>
    /// <param name="targetFillFrames">
    /// The latency to hold. It has to cover the larger of the two sides'
    /// blocks, or the reader runs dry. See <see cref="TargetFill"/>.
    /// </param>
    public DriftBuffer(int channels, int targetFillFrames)
    {
        _channels = channels;
        _targetFill = Math.Max(targetFillFrames, Taps);
        _capacity = (int)BitOperations.RoundUpToPowerOf2((uint)((_targetFill + Taps) * (ResyncFactor + 1)));
        _ring = new float[_capacity * channels];
    }

    /// <summary>
    /// How often any buffer ran dry or was flooded since the program started.
    /// Each time is a gap or a jump that a listener can hear.
    /// </summary>
    public static long Breaks => Interlocked.Read(ref s_breaks);

    public int FillFrames => (int)(Volatile.Read(ref _writeIndex) - Volatile.Read(ref _readIndex));

    /// <summary>
    /// The fill to hold between two devices: one block of each side, the
    /// filter's reach, and some allowance for threads that wake late.
    /// </summary>
    public static int TargetFill(int writerBlockFrames, int readerBlockFrames, int sampleRate) =>
        writerBlockFrames + readerBlockFrames + Taps + (int)Math.Ceiling(sampleRate * WakeAllowanceSeconds);

    /// <summary>Writer thread. Drops what does not fit when the reader has stalled.</summary>
    public void Write(ReadOnlySpan<float> interleaved)
    {
        int frames = interleaved.Length / _channels;
        long writeIndex = _writeIndex;
        long used = writeIndex - Volatile.Read(ref _readIndex);
        if (used + frames > _capacity) return;

        int offset = (int)(writeIndex & (_capacity - 1));
        int first = Math.Min(frames, _capacity - offset);
        interleaved[..(first * _channels)].CopyTo(_ring.AsSpan(offset * _channels));
        interleaved[(first * _channels)..(frames * _channels)].CopyTo(_ring);
        if (_riseLeft > 0) Rise(interleaved, writeIndex, frames);
        Volatile.Write(ref _writeIndex, writeIndex + frames);
    }

    /// <summary>
    /// Listening often begins in the middle of a sound, and Windows hands over
    /// silence until then. The first sound of a stream comes up over a few
    /// milliseconds, because starting mid-wave is a click.
    /// </summary>
    private void Rise(ReadOnlySpan<float> interleaved, long writeIndex, int frames)
    {
        int frame = 0;
        if (_riseLeft == FadeFrames)
        {
            int sample = interleaved[..(frames * _channels)].IndexOfAnyExcept(0f);
            if (sample < 0) return;
            frame = sample / _channels;
        }
        for (; frame < frames && _riseLeft > 0; frame++, _riseLeft--)
        {
            float gain = 1f - (float)_riseLeft / FadeFrames;
            int at = (int)((writeIndex + frame) & (_capacity - 1)) * _channels;
            for (int channel = 0; channel < _channels; channel++) _ring[at + channel] *= gain;
        }
    }

    /// <summary>
    /// Reader thread. Always fills the whole span, with silence while the
    /// buffer refills after a start or an underrun.
    /// </summary>
    public void Read(Span<float> interleaved)
    {
        interleaved.Clear();
        int frames = interleaved.Length / _channels;
        long readIndex = _readIndex;
        long available = Volatile.Read(ref _writeIndex) - readIndex;

        bool flooded = available > (long)_targetFill * ResyncFactor;
        if (!_primed || flooded)
        {
            if (available < _targetFill) return;
            if (flooded && _primed) Interlocked.Increment(ref s_breaks);
            // Start, or restart, exactly one target's worth behind the writer.
            readIndex += available - _targetFill;
            Volatile.Write(ref _readIndex, readIndex);
            available = _targetFill;
            _position = 0;
            _smoothedFill = _targetFill;
            _primed = true;
            _fadeLeft = FadeFrames;
        }

        double ratio = ControlledRatio(available);
        long needed = (long)Math.Ceiling(_position + frames * ratio) + Taps;
        if (available < needed)
        {
            // Ran dry. What is left goes out fading, so the gap is not a click.
            _integral = 0;
            Interlocked.Increment(ref s_breaks);
            ReadFading(interleaved);
            return;
        }
        Resample(interleaved, frames, ratio, readIndex);
        if (_fadeLeft > 0) FadeIn(interleaved, frames);
    }

    /// <summary>
    /// Reader. The last read from a buffer that is going away: whatever is
    /// left, up to one block, fading to nothing. Silence once it has faded.
    /// </summary>
    public void ReadFading(Span<float> interleaved)
    {
        interleaved.Clear();
        if (!_primed) return;
        _primed = false;

        long readIndex = _readIndex;
        long available = Volatile.Read(ref _writeIndex) - readIndex;
        int frames = (int)Math.Min(interleaved.Length / _channels, available - Taps - 1);
        if (frames <= 0) return;
        Span<float> used = interleaved[..(frames * _channels)];
        Resample(used, frames, 1, readIndex);
        for (int frame = 0; frame < frames; frame++)
        {
            float gain = 1f - (frame + 1f) / frames;
            for (int channel = 0; channel < _channels; channel++) used[frame * _channels + channel] *= gain;
        }
    }

    /// <summary>Sound that starts mid-wave is a click, so it comes up over a few milliseconds.</summary>
    private void FadeIn(Span<float> interleaved, int frames)
    {
        for (int frame = 0; frame < frames && _fadeLeft > 0; frame++, _fadeLeft--)
        {
            float gain = 1f - (float)_fadeLeft / FadeFrames;
            for (int channel = 0; channel < _channels; channel++) interleaved[frame * _channels + channel] *= gain;
        }
    }

    private double ControlledRatio(long available)
    {
        _smoothedFill += FillSmoothing * (available - _smoothedFill);
        double error = (_smoothedFill - _targetFill) / _targetFill;
        _integral = Math.Clamp(_integral + IntegralGain * error, -MaxCorrection, MaxCorrection);
        return 1.0 + Math.Clamp(ProportionalGain * error + _integral, -MaxCorrection, MaxCorrection);
    }

    private void Resample(Span<float> interleaved, int frames, double ratio, long readIndex)
    {
        int mask = _capacity - 1;
        double position = _position;

        for (int frame = 0; frame < frames; frame++)
        {
            long whole = (long)position;
            double scaledPhase = (position - whole) * Phases;
            int phase = (int)scaledPhase;
            float blend = (float)(scaledPhase - phase);
            ReadOnlySpan<float> low = Filter.AsSpan(phase * Taps, Taps);
            ReadOnlySpan<float> high = Filter.AsSpan((phase + 1) * Taps, Taps);
            Span<float> output = interleaved.Slice(frame * _channels, _channels);

            for (int tap = 0; tap < Taps; tap++)
            {
                float coefficient = low[tap] + (high[tap] - low[tap]) * blend;
                int input = (int)((readIndex + whole + tap) & mask) * _channels;
                for (int channel = 0; channel < output.Length; channel++)
                {
                    output[channel] += _ring[input + channel] * coefficient;
                }
            }
            position += ratio;
        }

        long consumed = (long)position;
        _position = position - consumed;
        Volatile.Write(ref _readIndex, readIndex + consumed);
    }

    // A windowed sinc, one row of taps per fractional position, plus one row
    // so that the last phase can blend towards the next frame.
    private static float[] BuildFilter(double cutoff)
    {
        const double beta = 8.0;
        const double half = Taps / 2.0;
        var filter = new float[(Phases + 1) * Taps];
        for (int phase = 0; phase <= Phases; phase++)
        {
            double fraction = (double)phase / Phases;
            double sum = 0;
            var row = new double[Taps];
            for (int tap = 0; tap < Taps; tap++)
            {
                double distance = tap - (half - 1.0) - fraction;
                double argument = 1.0 - distance / half * (distance / half);
                double window = argument <= 0 ? 0 : BesselI0(beta * Math.Sqrt(argument)) / BesselI0(beta);
                row[tap] = cutoff * Sinc(cutoff * distance) * window;
                sum += row[tap];
            }
            for (int tap = 0; tap < Taps; tap++) filter[phase * Taps + tap] = (float)(row[tap] / sum);
        }
        return filter;
    }

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        for (int k = 1; k < 32; k++)
        {
            term *= x / (2.0 * k) * (x / (2.0 * k));
            sum += term;
        }
        return sum;
    }

    private static double Sinc(double x) =>
        Math.Abs(x) < 1e-9 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
}
