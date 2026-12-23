using Rill.Core.Audio;
using Rill.Core.Settings;

namespace Rill.Core.Tests;

public class AudioTests
{
    private const int Block = AudioFormat.PeriodFrames;

    private static float[] Constant(float value, int frames = Block)
    {
        var samples = new float[frames * AudioFormat.Channels];
        Array.Fill(samples, value);
        return samples;
    }

    /// <summary>Two threads on clocks that differ by <paramref name="ppm"/>, each waking a little late at random.</summary>
    private static int SilentBlocks(double ppm, double seconds)
    {
        var buffer = new DriftBuffer(1, DriftBuffer.TargetFill(Block, Block, AudioFormat.SampleRate));
        var random = new Random(7);
        double writerPeriod = Block / (AudioFormat.SampleRate * (1 + ppm * 1e-6));
        double readerPeriod = Block / (double)AudioFormat.SampleRate;
        float[] input = Enumerable.Repeat(1f, Block).ToArray();
        var output = new float[Block];
        long writes = 0, reads = 0;
        bool started = false;
        int silent = 0;
        double writerAt = 0.0013, readerAt = 0;
        while (readerAt < seconds)
        {
            if (writerAt <= readerAt)
            {
                buffer.Write(input);
                writerAt = 0.0013 + ++writes * writerPeriod + random.NextDouble() * 0.001;
            }
            else
            {
                buffer.Read(output);
                bool isSilent = output[Block / 2] == 0;
                started |= !isSilent;
                if (started && isSilent) silent++;
                readerAt = ++reads * readerPeriod + random.NextDouble() * 0.001;
            }
        }
        Assert.True(started);
        return silent;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    [InlineData(-300)]
    public void Drifting_clocks_never_drop_out(double ppm) => Assert.Equal(0, SilentBlocks(ppm, 600));

    [Fact]
    public void Buffer_keeps_the_waveform()
    {
        var buffer = new DriftBuffer(1, DriftBuffer.TargetFill(Block, Block, AudioFormat.SampleRate));
        var input = new float[Block];
        var output = new float[Block];
        double phase = 0, energy = 0;
        int counted = 0;
        for (int i = 0; i < 400; i++)
        {
            for (int n = 0; n < Block; n++, phase += 2 * Math.PI * 1000 / AudioFormat.SampleRate) input[n] = (float)Math.Sin(phase);
            buffer.Write(input);
            buffer.Read(output);
            if (i < 100) continue;
            foreach (float sample in output) energy += sample * sample;
            counted += Block;
        }
        Assert.Equal(Math.Sqrt(0.5), Math.Sqrt(energy / counted), 0.005);
    }

    [Fact]
    public void Buffer_recovers_after_the_writer_stops()
    {
        var buffer = new DriftBuffer(AudioFormat.Channels, 1000);
        float[] output = Constant(9);
        for (int i = 0; i < 10; i++) buffer.Write(Constant(0.5f));
        for (int i = 0; i < 20; i++) buffer.Read(output);
        Assert.All(output, sample => Assert.Equal(0, sample));
        for (int i = 0; i < 5; i++) buffer.Write(Constant(0.5f));
        buffer.Read(output);
        Assert.Equal(0.5f, output[^1], 0.001f);
    }

    [Fact]
    public void Gain_glides_instead_of_jumping()
    {
        var gain = new SmoothedGain(1) { Target = 0 };
        float[] samples = Constant(1, 1200);
        gain.Apply(samples);
        for (int i = 2; i < samples.Length; i += 2) Assert.True(samples[i - 2] - samples[i] < 0.002f);
        Assert.Equal(0, samples[^1]);
    }

    [Fact]
    public void Mix_of_loud_sources_stays_below_full_scale()
    {
        var bus = new MixBus();
        var inputs = Enumerable.Range(0, 3).Select(_ => new DriftBuffer(AudioFormat.Channels, 600)).ToArray();
        bus.SetChannels(inputs.Select(input =>
        {
            var channel = new MixChannel();
            channel.SetInputs([input]);
            channel.Gain.Target = 1;
            return channel;
        }));
        var output = new float[Block * AudioFormat.Channels];
        for (int i = 0; i < 50; i++)
        {
            foreach (DriftBuffer input in inputs) input.Write(Constant(0.9f));
            bus.Render(output);
            Assert.All(output, sample => Assert.InRange(sample, -Limiter.Ceiling - 1e-4f, Limiter.Ceiling + 1e-4f));
        }
        Assert.True(output[^1] > 0.9f);
    }

    [Fact]
    public void Mix_adds_sources_and_feeds_the_monitor()
    {
        var bus = new MixBus();
        var first = new DriftBuffer(AudioFormat.Channels, 600);
        var second = new DriftBuffer(AudioFormat.Channels, 600);
        var channel = new MixChannel();
        channel.SetInputs([first, second]);
        channel.Gain.Target = 0.5f;
        bus.SetChannels([channel]);
        var monitor = new DriftBuffer(AudioFormat.Channels, 600);
        bus.SetMonitor(monitor);

        var output = new float[Block * AudioFormat.Channels];
        for (int i = 0; i < 20; i++)
        {
            first.Write(Constant(0.4f));
            second.Write(Constant(0.2f));
            bus.Render(output);
        }
        Assert.Equal(0.3f, output[^1], 0.001f);
        Assert.Equal(0.3f, bus.Meter.Take(), 0.001f);
        Assert.Equal(0, bus.Meter.Take());
        Assert.True(monitor.FillFrames > 0);
    }

    /// <summary>The largest change from one frame to the next; a click is a large one.</summary>
    private static float LargestStep(float[] output) =>
        Enumerable.Range(1, output.Length / AudioFormat.Channels - 1)
            .Max(frame => Math.Abs(output[frame * AudioFormat.Channels] - output[(frame - 1) * AudioFormat.Channels]));

    [Fact]
    public void Sound_comes_up_gently_when_a_source_starts()
    {
        var bus = new MixBus();
        var input = new DriftBuffer(AudioFormat.Channels, 600);
        var channel = new MixChannel();
        channel.SetInputs([input]);
        channel.Gain.Target = 1;
        bus.SetChannels([channel]);
        var output = new float[Block * AudioFormat.Channels];
        for (int i = 0; i < 10; i++) bus.Render(output);

        float largest = 0;
        for (int i = 0; i < 20; i++)
        {
            float before = output[^AudioFormat.Channels];
            input.Write(Constant(0.5f));
            bus.Render(output);
            largest = Math.Max(largest, Math.Max(LargestStep(output), Math.Abs(output[0] - before)));
        }
        Assert.Equal(0.5f, output[^1], 0.001f);
        Assert.True(largest < 0.01f, $"Jumped by {largest}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sound_goes_down_gently_when_a_source_leaves(bool wholeSource)
    {
        var bus = new MixBus();
        var input = new DriftBuffer(AudioFormat.Channels, 600);
        var channel = new MixChannel();
        channel.SetInputs([input]);
        channel.Gain.Target = 1;
        bus.SetChannels([channel]);
        var output = new float[Block * AudioFormat.Channels];
        for (int i = 0; i < 20; i++) { input.Write(Constant(0.5f)); bus.Render(output); }
        Assert.Equal(0.5f, output[^1], 0.001f);

        channel.SetInputs([]);
        if (wholeSource) bus.SetChannels([]);
        float before = output[^AudioFormat.Channels];
        bus.Render(output);
        float largest = Math.Max(LargestStep(output), Math.Abs(output[0] - before));
        Assert.True(largest < 0.01f, $"Jumped by {largest}, starts {output[0]}, middle {output[Block]}");
        Assert.Equal(0, output[^1]);

        bus.Render(output);
        Assert.All(output, sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void Sound_that_is_already_playing_comes_up_gently()
    {
        var input = new DriftBuffer(AudioFormat.Channels, 600);
        var output = new float[Block * AudioFormat.Channels];
        float largest = 0, last = 0;
        for (int i = 0; i < 20; i++)
        {
            // Silence first, as Windows gives it, then sound at full level.
            input.Write(Constant(i < 5 ? 0 : 0.5f));
            input.Read(output);
            largest = Math.Max(largest, Math.Max(LargestStep(output), Math.Abs(output[0] - last)));
            last = output[^AudioFormat.Channels];
        }
        Assert.Equal(0.5f, last, 0.001f);
        Assert.True(largest < 0.01f, $"Jumped by {largest}");
    }

    [Fact]
    public void Running_dry_fades_instead_of_cutting()
    {
        var input = new DriftBuffer(AudioFormat.Channels, 600);
        var output = new float[Block * AudioFormat.Channels];
        for (int i = 0; i < 20; i++) { input.Write(Constant(0.5f)); input.Read(output); }
        float last = output[^AudioFormat.Channels];
        Assert.Equal(0.5f, last, 0.001f);

        long breaks = DriftBuffer.Breaks;
        input.Read(output);
        Assert.Equal(breaks + 1, DriftBuffer.Breaks);
        Assert.True(Math.Max(LargestStep(output), Math.Abs(output[0] - last)) < 0.01f);
        Assert.Equal(0, output[^1]);
    }

    [Fact]
    public void Rendering_does_not_allocate()
    {
        var bus = new MixBus();
        var input = new DriftBuffer(AudioFormat.Channels, 600);
        var channel = new MixChannel();
        channel.SetInputs([input]);
        bus.SetChannels([channel]);
        float[] block = Constant(0.1f);
        var output = new float[block.Length];
        for (int i = 0; i < 100; i++) { input.Write(block); bus.Render(output); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { input.Write(block); bus.Render(output); }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 1)]
    [InlineData(150, 2.25)]
    [InlineData(999, 2.25)]
    public void Volume_maps_to_gain(int percent, float gain) => Assert.Equal(gain, Loudness.ToGain(percent), 0.0001f);
}
