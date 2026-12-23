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

    /// <summary>Returns what the app printed on its way out.</summary>
    private static string StopTone(Process process)
    {
        process.StandardInput.Close();
        string said = process.StandardOutput.ReadToEnd().Trim();
        Assert.True(process.WaitForExit(5000));
        Assert.Equal(0, process.ExitCode);
        process.Dispose();
        return said;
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
            long breaks = DriftBuffer.Breaks;
            float[] heard = Record(20);
            log.WriteLine($"buffers ran dry or over {DriftBuffer.Breaks - breaks} times");
            log.WriteLine($"Rill lost audio (sources, cable) {engine.Glitches}");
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

    /// <summary>
    /// A long listen for clicks, with everything that could cause one written
    /// down next to the time it happened. Only runs when RILL_SOAK is set,
    /// because it takes minutes.
    /// </summary>
    [Fact]
    public void Stays_clean_for_minutes()
    {
        if (Environment.GetEnvironmentVariable("RILL_SOAK") is null)
        {
            log.WriteLine("Left out: RILL_SOAK is not set");
            return;
        }
        // A long stretch showed nothing, and the one click ever seen came soon
        // after a start, so most of the time goes to starting again and again.
        const int alone = 20, mixed = 20, rounds = 8, apart = 2;

        Process tone = StartTone();
        var source = new SourceSettings { Kind = SourceKind.App, Target = ToneApp, Volume = Loudness.Max };
        var clock = Stopwatch.StartNew();
        var events = new List<string>();
        void Note(string text, double? at = null)
        {
            lock (events) events.Add($"{at ?? clock.Elapsed.TotalSeconds,8:F2}s {text}");
        }

        // The app as Windows hands it over, before any of Rill's own work.
        var app = new Tap((alone + rounds * (mixed + apart) + 20) * AudioFormat.SampleRate, clock);
        // The virtual microphone, as another program would hear it.
        var heard = new Tap((alone + rounds * (mixed + apart) + 20) * AudioFormat.SampleRate, clock);
        using var engine = new MixEngine(_backend);
        using var done = new CancellationTokenSource();
        long breaksAtStart = DriftBuffer.Breaks;
        IAudioStream? appStream = null, heardStream = null;
        // The app joining or leaving the mix changes the sound, as it should.
        var changes = new List<double>();
        // A buffer running dry is heard a moment later. It happens when this
        // machine holds the audio threads up, and is listed, not failed on:
        // the test is after clicks that nothing explains.
        var dry = new List<double>();
        var lates = new List<Tap>();

        var watcher = new Thread(() =>
        {
            TimeSpan last = clock.Elapsed;
            (long, long) glitches = default;
            long breaks = 0, appGlitches = 0, heardGlitches = 0;
            string state = "";
            while (!done.IsCancellationRequested)
            {
                Thread.Sleep(5);
                TimeSpan now = clock.Elapsed;
                if ((now - last).TotalMilliseconds > 40) Note($"this thread was held up for {(now - last).TotalMilliseconds:F0} ms");
                last = now;

                (long, long) current = engine.Glitches;
                if (current != glitches) Note($"Rill lost audio: sources {current.Item1}, cable {current.Item2}");
                glitches = current;
                long broke = DriftBuffer.Breaks - breaksAtStart;
                if (broke != breaks)
                {
                    Note($"a buffer ran dry or over ({broke})");
                    lock (dry) dry.Add(now.TotalSeconds);
                }
                breaks = broke;
                long lostApp = appStream?.Glitches ?? 0, lostHeard = heardStream?.Glitches ?? 0;
                if (lostApp != appGlitches) Note($"the test's own listen to the app lost audio ({lostApp})");
                if (lostHeard != heardGlitches) Note($"the test's recording lost audio ({lostHeard})");
                (appGlitches, heardGlitches) = (lostApp, lostHeard);
                string seen = engine.Status.Sources.TryGetValue(source.Id, out SourceStatus status) ? status.State.ToString() : "";
                if (seen != state) Note($"source is {seen}");
                state = seen;
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };

        string said;
        try
        {
            appStream = _backend.CaptureProcess(tone.Id, app.Take);
            heardStream = _backend.CaptureDevice(CableOutput.Id, heard.Take);
            watcher.Start();
            Thread.Sleep(TimeSpan.FromSeconds(alone));

            engine.Start();
            for (int round = 0; round < rounds; round++)
            {
                changes.Add(clock.Elapsed.TotalSeconds);
                Note("Rill starts mixing the app");
                engine.Apply(new RillSettings { Sources = [source] });

                // A second recorder that starts while the mix is running, as
                // a streaming program does. A jump that only it hears is its
                // own start; one that both hear is in the sound itself.
                Thread.Sleep(1500);
                var late = new Tap((mixed + 5) * AudioFormat.SampleRate, clock, skipSeconds: 0.25);
                lates.Add(late);
                Note($"recorder {round + 1} opens");
                using (_backend.CaptureDevice(CableOutput.Id, late.Take))
                {
                    Thread.Sleep(TimeSpan.FromSeconds(mixed) - TimeSpan.FromMilliseconds(2000));
                }
                Thread.Sleep(500);
                changes.Add(clock.Elapsed.TotalSeconds);
                Note("Rill stops mixing the app");
                engine.Apply(new RillSettings());
                Thread.Sleep(TimeSpan.FromSeconds(apart));
            }
            Note("recording ends");
        }
        finally
        {
            done.Cancel();
            watcher.Join();
            heardStream?.Dispose();
            appStream?.Dispose();
            said = StopTone(tone);
        }

        log.WriteLine($"the tone app says: {said}");
        log.WriteLine($"breaks {DriftBuffer.Breaks - breaksAtStart}, Rill glitches {engine.Glitches}");
        bool Expected(double at) => changes.Any(change => at > change - 0.3 && at < change + 1);
        bool Dry(double at) => dry.Any(time => at > time - 0.5 && at < time + 0.5);
        foreach ((double at, double size) in app.Jumps()) Note($"JUMP in app, size {size:F4}", at);
        foreach ((double at, double size) in heard.Jumps())
        {
            Note($"{(Expected(at) ? "change" : Dry(at) ? "gap" : "JUMP")} in microphone, size {size:F4}", at);
        }
        int lateJumps = 0;
        for (int i = 0; i < lates.Count; i++)
        {
            foreach ((double at, double size) in lates[i].Jumps())
            {
                lateJumps += Dry(at) ? 0 : 1;
                Note($"{(Dry(at) ? "gap" : "JUMP")} in recorder {i + 1}, {at - lates[i].StartedAt:F2}s after it opened, size {size:F4}", at);
                Note($"    recorder {i + 1} around it: {lates[i].Around(at)}", at);
                Note($"    microphone around it: {heard.Around(at)}", at);
                Note($"    app around it:        {app.Around(at)}", at);
            }
        }
        foreach ((double at, _) in heard.Jumps().Where(jump => !Expected(jump.At)))
        {
            Note($"    microphone around it: {heard.Around(at)}", at);
            Note($"    app around it:        {app.Around(at)}", at);
        }
        log.WriteLine($"app: {app.Summary()}");
        log.WriteLine($"late recorders: {string.Join("; ", lates.Select(late => late.Summary()))}");
        log.WriteLine($"microphone: {heard.Summary()}");
        foreach (string line in events.OrderBy(line => line, StringComparer.Ordinal)) log.WriteLine(line);

        Assert.DoesNotContain(heard.Jumps(), jump => !Expected(jump.At) && !Dry(jump.At));
        Assert.Equal(0, lateJumps);
    }

    /// <summary>
    /// Keeps a recording of a steady sine and finds the places where it stops
    /// being one. Each sample of a sine follows from the two before it, so a
    /// lost, repeated or shifted stretch stands out however small it is.
    /// </summary>
    private sealed class Tap(int capacity, Stopwatch clock, double skipSeconds = 0.5)
    {
        // The first moments belong to the devices starting up.
        private readonly int _skip = (int)(skipSeconds * AudioFormat.SampleRate);

        public double StartedAt => _startedAt;

        /// <summary>Loudness of each 2 ms around a moment, to see what a jump looks like.</summary>
        public string Around(double at)
        {
            const int step = AudioFormat.SampleRate / 500;
            int middle = (int)((at - _startedAt) * AudioFormat.SampleRate);
            var parts = new List<string>();
            for (int start = middle - 15 * step; start < middle + 25 * step; start += step)
            {
                if (start < 0 || start + step > _count) continue;
                parts.Add(Rms(_samples.AsSpan(start, step)).ToString("F2"));
            }
            return string.Join(' ', parts);
        }

        private static readonly double Turn = 2 * Math.Cos(2 * Math.PI * 440 / AudioFormat.SampleRate);
        private readonly float[] _samples = new float[capacity];
        private int _count;
        private double _startedAt = -1;

        public void Take(ReadOnlySpan<float> block)
        {
            if (_startedAt < 0) _startedAt = clock.Elapsed.TotalSeconds;
            for (int i = 0; i < block.Length && _count < _samples.Length; i += AudioFormat.Channels) _samples[_count++] = block[i];
        }

        private IEnumerable<(int At, double Size)> Find()
        {
            for (int i = Math.Max(2, _skip); i < _count; i++)
            {
                double off = Math.Abs(_samples[i] - Turn * _samples[i - 1] + _samples[i - 2]);
                if (off < 0.004) continue;
                // One click, not every sample of it.
                int end = Math.Min(_count, i + AudioFormat.SampleRate / 20);
                for (int j = i + 1; j < end; j++)
                {
                    off = Math.Max(off, Math.Abs(_samples[j] - Turn * _samples[j - 1] + _samples[j - 2]));
                }
                yield return (i, off);
                i = end;
            }
        }

        /// <summary>When each jump happened on the shared clock, and how far off the sine it was.</summary>
        public List<(double At, double Size)> Jumps() =>
            [.. Find().Select(jump => (_startedAt + jump.At / (double)AudioFormat.SampleRate, jump.Size))];

        public string Summary()
        {
            double worst = 0, sum = 0;
            for (int i = Math.Max(2, _skip); i < _count; i++)
            {
                worst = Math.Max(worst, Math.Abs(_samples[i] - Turn * _samples[i - 1] + _samples[i - 2]));
                sum += _samples[i] * _samples[i];
            }
            return $"{_count / (double)AudioFormat.SampleRate:F1} s from {_startedAt:F2}s, rms {Math.Sqrt(sum / Math.Max(1, _count)):F4}, " +
                   $"worst departure from a sine {worst:F5}, jumps {Find().Count()}";
        }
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

            foreach (IGrouping<string, int> found in _backend.FindAppProcesses(new HashSet<string> { WebApp }))
            {
                log.WriteLine($"listening to {string.Join(", ", found)}");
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
            // Heard once, not once for each process that could have brought it along.
            if (mode == "tone") Assert.Equal(0.25, level, 0.02);
        }
        finally
        {
            web.StandardInput.Close();
            if (!web.WaitForExit(5000)) web.Kill(entireProcessTree: true);
        }
    }
}
