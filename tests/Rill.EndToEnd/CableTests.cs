using System.Diagnostics;
using Rill.Core.Audio;
using Rill.Core.Engine;
using Rill.Core.Settings;
using Rill.Windows;
using Xunit.Abstractions;

namespace Rill.EndToEnd;

/// <summary>
/// Real audio on a real Windows with VB-CABLE installed. Run these with
/// nothing else playing.
/// </summary>
public sealed class CableTests(ITestOutputHelper log) : IDisposable
{
    private const string ToneApp = "Rill.Tone.exe";
    private const double ToneRms = 0.25 / 1.41421356;

    private readonly WindowsAudioBackend _backend = new();

    public void Dispose() => _backend.Dispose();

    private AudioDevice CableOutput => _backend.GetDevices().First(d => d is { Flow: DeviceFlow.Capture, IsVirtualCable: true });

    private AudioDevice CableInput => _backend.GetDevices().First(d =>
        d is { Flow: DeviceFlow.Render, IsVirtualCable: true } && !d.Name.Contains("16"));

    /// <summary>Records what an app would hear from the virtual microphone. Left channel only.</summary>
    private float[] Record(double seconds)
    {
        // Filled without allocating, so that this test does not disturb the audio it measures.
        var samples = new float[(int)((seconds + 1) * AudioFormat.SampleRate)];
        int count = 0;
        using (IAudioStream capture = _backend.CaptureDevice(CableOutput.Id, block =>
        {
            for (int i = 0; i < block.Length && count < samples.Length; i += AudioFormat.Channels) samples[count++] = block[i];
        }))
        {
            Thread.Sleep(TimeSpan.FromSeconds(seconds + 0.5));
            log.WriteLine($"capture glitches {capture.Glitches}");
        }
        // The first moments belong to the devices starting up.
        return [.. samples.Take(count).Skip(AudioFormat.SampleRate / 4).Take((int)(seconds * AudioFormat.SampleRate))];
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float sample in samples) sum += sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }

    private static double Frequency(float[] samples) =>
        samples.Zip(samples.Skip(1)).Count(pair => pair.First < 0 && pair.Second >= 0)
        * (double)AudioFormat.SampleRate / samples.Length;

    /// <summary>The quietest and loudest stretch of 10 ms; a gap or a click pulls them apart.</summary>
    private static (double Low, double High) Range(float[] samples)
    {
        double[] blocks = [.. samples.Chunk(AudioFormat.PeriodFrames).Where(b => b.Length == AudioFormat.PeriodFrames).Select(b => Rms(b))];
        return (blocks.Min(), blocks.Max());
    }

    private static Process StartTone()
    {
        var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, ToneApp))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!;
        Assert.Equal("playing", process.StandardOutput.ReadLine());
        return process;
    }

    private static void StopTone(Process process)
    {
        process.StandardInput.Close();
        Assert.True(process.WaitForExit(5000));
        Assert.Equal(0, process.ExitCode);
        process.Dispose();
    }

    private static void WaitFor(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), "Timed out");
            Thread.Sleep(50);
        }
    }

    [Fact]
    public void Finds_both_sides_of_the_cable()
    {
        foreach (AudioDevice device in _backend.GetDevices()) log.WriteLine(device.ToString());
        Assert.Equal(CableInput.Adapter, CableOutput.Adapter);
    }

    [Fact]
    public void Carries_a_tone_through_the_cable()
    {
        long frame = 0;
        using IAudioStream stream = _backend.Render(CableInput.Id, block =>
        {
            for (int i = 0; i < block.Length; i += 2, frame++)
            {
                block[i] = block[i + 1] = 0.25f * (float)Math.Sin(2 * Math.PI * 1000 * frame / AudioFormat.SampleRate);
            }
        });
        float[] heard = Record(5);
        (double low, double high) = Range(heard);
        log.WriteLine($"render glitches {stream.Glitches}");
        log.WriteLine($"rms {Rms(heard):F4} frequency {Frequency(heard):F1} range {low:F4}..{high:F4}");
        Assert.Equal(1000, Frequency(heard), 2.0);
        Assert.Equal(ToneRms, Rms(heard), 0.01);
        Assert.InRange(low, ToneRms * 0.9, ToneRms * 1.1);
    }

    [Fact]
    public void Mixes_an_app_into_the_virtual_microphone()
    {
        Process tone = StartTone();
        var source = new SourceSettings { Kind = SourceKind.App, Target = ToneApp, Volume = Loudness.Max };
        using var engine = new MixEngine(_backend);
        try
        {
            Assert.Contains(_backend.GetApps(), app => app.Executable == ToneApp && app.IsPlaying);

            engine.Apply(new RillSettings { Sources = [source] });
            engine.Start();
            WaitFor(() => engine.Status.Sources.GetValueOrDefault(source.Id).State == SourceState.Running);
            Thread.Sleep(1000);
            engine.TakeSourceLevel(source.Id);
            Thread.Sleep(500);
            Assert.Equal(0.25 * Loudness.ToGain(Loudness.Max), engine.TakeSourceLevel(source.Id), 0.03);

            // This machine has no other output, so the tone also reaches the
            // cable directly. Both are the same steady sine: whatever their
            // phase, the sum is louder than the direct one and never varies.
            float[] heard = Record(20);
            (double low, double high) = Range(heard);
            log.WriteLine($"rms {Rms(heard):F4} frequency {Frequency(heard):F1} range {low:F4}..{high:F4}");

            // The two copies drift against each other slowly, which nobody
            // hears. A sudden change between neighbours would be a click.
            double[] blocks = [.. heard.Chunk(AudioFormat.PeriodFrames).Select(block => Rms(block))];
            double step = blocks.Zip(blocks.Skip(1)).Take(blocks.Length - 2).Max(pair => Math.Abs(pair.First - pair.Second));
            log.WriteLine($"largest step between 10 ms blocks {step:F4}");
            Assert.Equal(440, Frequency(heard), 1.0);
            Assert.True(low > ToneRms * 1.15, "The app is missing from the mix or drops out");
        }
        finally
        {
            StopTone(tone);
        }
        WaitFor(() => engine.Status.Sources[source.Id].State == SourceState.Waiting);

        // Rill picks the app up again when it comes back.
        tone = StartTone();
        WaitFor(() => engine.Status.Sources[source.Id].State == SourceState.Running);
        StopTone(tone);
    }

    [Fact]
    public void Captures_all_computer_sound()
    {
        // The listener runs as a process of its own: Windows leaves the
        // listening process and everything it started out of what it hears,
        // and the tone is started by this process.
        Process tone = StartTone();
        using var listener = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, ToneApp), "listen")
        {
            RedirectStandardOutput = true,
        })!;
        string heard = listener.StandardOutput.ReadToEnd();
        Assert.True(listener.WaitForExit(10000));
        StopTone(tone);
        Assert.Equal(0.25, double.Parse(heard, System.Globalization.CultureInfo.InvariantCulture), 0.03);
    }

    [Fact]
    public void Leaves_its_own_sound_out_of_the_computer_sound()
    {
        // Otherwise the monitor would feed the mix back into itself.
        Process tone = StartTone();
        float peak = 0;
        using (_backend.CaptureSystem(block => { foreach (float sample in block) peak = Math.Max(peak, Math.Abs(sample)); }))
        {
            Thread.Sleep(1500);
        }
        StopTone(tone);
        Assert.Equal(0, peak);
    }

    [Fact]
    public void Changes_the_default_device()
    {
        // The test machine has no devices but the cable's, which has two for playing.
        AudioDevice[] outputs = [.. _backend.GetDevices().Where(device => device.Flow == DeviceFlow.Render)];
        AudioDevice before = outputs.Single(device => device.IsDefault);
        AudioDevice other = outputs.FirstOrDefault(device => !device.IsDefault) ?? before;
        try
        {
            _backend.SetDefaultDevice(other.Id);
            Assert.Equal(other.Id, _backend.GetDevices().Single(d => d is { Flow: DeviceFlow.Render, IsDefault: true }).Id);
        }
        finally
        {
            _backend.SetDefaultDevice(before.Id);
        }
        Assert.Equal(before.Id, _backend.GetDevices().Single(d => d is { Flow: DeviceFlow.Render, IsDefault: true }).Id);
    }

    /// <summary>
    /// Apps built on WebView2, such as Tauri apps, make their sound in
    /// helper processes that carry another name.
    /// </summary>
    [Theory]
    [InlineData("tone")]
    [InlineData("speech")]
    public async Task Mixes_an_app_whose_sound_comes_from_a_web_page(string mode)
    {
        const string WebApp = "Rill.Web.exe";
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "../../../../Rill.Web/bin/Release/net10.0-windows", WebApp));
        using var web = Process.Start(new ProcessStartInfo(path, mode)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!;
        var source = new SourceSettings { Kind = SourceKind.App, Target = WebApp, Volume = 100 };
        using var engine = new MixEngine(_backend);
        try
        {
            string? said = null;
            Task<bool> started = Task.Run(() =>
            {
                while ((said = web.StandardOutput.ReadLine()) is not null)
                {
                    log.WriteLine($"page: {said}");
                    if (said == "playing") return true;
                    if (said.StartsWith("error")) return false;
                }
                return false;
            });
            Assert.True(await Task.WhenAny(started, Task.Delay(TimeSpan.FromSeconds(60))) == started, "The page never answered");
            bool plays = await started;
            if (!plays && mode == "speech")
            {
                log.WriteLine("This machine has no voice to read with; nothing to measure.");
                return;
            }
            Assert.True(plays, said);
            Thread.Sleep(1500);

            Dictionary<int, ProcessInfo> processes = ProcessList.Snapshot().ToDictionary(process => process.Id);
            foreach (ProcessInfo process in processes.Values.Where(p => p.Executable is WebApp or "msedgewebview2.exe"))
            {
                string parent = processes.TryGetValue(process.ParentId, out ProcessInfo found) ? found.Executable : "gone";
                log.WriteLine($"process {process.Id} {process.Executable} parent {process.ParentId} {parent}");
            }
            foreach (AudioApp app in _backend.GetApps().Where(app => app.IsPlaying)) log.WriteLine($"playing: {app.Executable} ({app.Name})");

            Dictionary<int, bool> sessions = WindowsAudioBackend.GetSessions();
            foreach (ProcessInfo process in processes.Values.Where(p => p.Executable is WebApp or "msedgewebview2.exe"))
            {
                float peak = 0;
                using (_backend.CaptureProcess(process.Id, block =>
                {
                    foreach (float sample in block) peak = Math.Max(peak, Math.Abs(sample));
                }))
                {
                    Thread.Sleep(700);
                }
                string session = sessions.TryGetValue(process.Id, out bool active) ? (active ? "active session" : "idle session") : "no session";
                log.WriteLine($"listening to {process.Id} alone: peak {peak:F4}, {session}");
            }

            engine.Apply(new RillSettings { Sources = [source] });
            engine.Start();
            WaitFor(() => engine.Status.Sources.GetValueOrDefault(source.Id).State == SourceState.Running);
            Thread.Sleep(1000);
            engine.TakeSourceLevel(source.Id);
            Thread.Sleep(1500);
            float level = engine.TakeSourceLevel(source.Id);
            log.WriteLine($"level from the app {level:F4}");
            Assert.True(level > 0.02, "Rill hears nothing from the web page of the app");
        }
        finally
        {
            web.StandardInput.Close();
            if (!web.WaitForExit(5000)) web.Kill(entireProcessTree: true);
        }
    }
}
