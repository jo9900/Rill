using System.Collections.Concurrent;
using Rill.Core.Audio;
using Rill.Core.Settings;

namespace Rill.Core.Engine;

/// <summary>
/// Turns settings into running audio. A worker thread compares what is wanted
/// with what is running once a second, and at once when settings or devices
/// change, so apps that start late and devices that come back are picked up.
/// </summary>
public sealed class MixEngine : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AppInterval = TimeSpan.FromMilliseconds(250);

    private static readonly int BufferFrames = DriftBuffer.TargetFill(
        AudioFormat.PeriodFrames, AudioFormat.PeriodFrames, AudioFormat.SampleRate);

    private readonly IAudioBackend _backend;
    private readonly TimeProvider _time;
    private readonly MixBus _bus = new();
    private readonly ConcurrentDictionary<Guid, SourceRuntime> _sources = new();
    private readonly StreamSlot _cable;
    private readonly StreamSlot _monitor;
    private readonly SmoothedGain _monitorGain = new(1);
    private readonly AutoResetEvent _wake = new(false);

    private RillSettings _settings = new();
    private EngineStatus _status = new();
    private IReadOnlyList<AudioDevice> _devices = [];
    private int _devicesStale = 1;
    private Thread? _worker;
    private volatile bool _stopping;

    public MixEngine(IAudioBackend backend, TimeProvider? time = null)
    {
        _backend = backend;
        _time = time ?? TimeProvider.System;
        _cable = new StreamSlot(_time);
        _monitor = new StreamSlot(_time);
        _backend.DevicesChanged += OnDevicesChanged;
    }

    /// <summary>Raised on the worker thread.</summary>
    public event Action<EngineStatus>? StatusChanged;

    public EngineStatus Status => Volatile.Read(ref _status);

    public void Start()
    {
        _worker = new Thread(Run) { IsBackground = true, Name = "Rill engine" };
        _worker.Start();
    }

    /// <summary>Any thread. Volume and mute take effect immediately, the rest within moments.</summary>
    public void Apply(RillSettings settings)
    {
        Volatile.Write(ref _settings, settings);
        ApplyGains(settings);
        _wake.Set();
    }

    /// <summary>Loudest sample of the mix since the last call, as linear amplitude.</summary>
    public float TakeMixLevel() => _bus.Meter.Take();

    /// <summary>
    /// Audio lost so far by the streams that are open now: on the way in, and
    /// on the way out to the cable. For finding out where a click came from.
    /// </summary>
    public (long Sources, long Cable) Glitches
    {
        get
        {
            lock (_sources) return (_sources.Values.Sum(source => source.Glitches), _cable.Glitches);
        }
    }

    public float TakeSourceLevel(Guid id) =>
        _sources.TryGetValue(id, out SourceRuntime? source) ? source.Channel.Meter.Take() : 0;

    public void Dispose()
    {
        _backend.DevicesChanged -= OnDevicesChanged;
        _stopping = true;
        _wake.Set();
        _worker?.Join();
        _cable.Dispose();
        _monitor.Dispose();
        foreach (SourceRuntime source in _sources.Values) source.Dispose();
        _wake.Dispose();
    }

    /// <summary>One comparison of wanted and running. Public so that tests can step the engine.</summary>
    public void Reconcile()
    {
        RillSettings settings = Volatile.Read(ref _settings);
        if (Interlocked.Exchange(ref _devicesStale, 0) == 1)
        {
            try
            {
                _devices = _backend.GetDevices();
            }
            catch (AudioBackendException)
            {
                Volatile.Write(ref _devicesStale, 1);
            }
        }

        AudioDevice? cable = FindCable(settings.CableId);
        ReconcileSources(settings, cable is not null);
        // Sources may have been created just now, with their gain at zero.
        ApplyGains(settings);
        CableState cableState = ReconcileCable(cable);
        SourceStatus monitor = ReconcileMonitor(settings.Monitor, cableState == CableState.Running);

        Publish(new EngineStatus
        {
            Cable = cableState,
            CableFault = _cable.Fault,
            CableInput = cable,
            CableOutput = cable is null ? null : FindRecordingSide(cable),
            CableIsDefaultOutput = _devices.Any(device =>
                device is { Flow: DeviceFlow.Render, IsDefault: true, IsVirtualCable: true }),
            CableIsDefaultInput = _devices.Any(device =>
                device is { Flow: DeviceFlow.Capture, IsDefault: true, IsVirtualCable: true }),
            Monitor = monitor,
            Sources = settings.Sources.ToDictionary(source => source.Id, source => _sources[source.Id].Status),
            Devices = _devices,
        });
    }

    private void Run()
    {
        while (!_stopping)
        {
            try
            {
                Reconcile();
            }
            catch (Exception exception)
            {
                // Windows can fail in ways nobody listed, for example while
                // its audio service restarts. The next round tries again.
                Journal.Write(exception.ToString());
            }
            // An app can start playing from a process that did not exist a
            // moment ago, and its first words should not be lost.
            bool watchesApps = Volatile.Read(ref _settings).Sources.Any(source => source.Kind == SourceKind.App);
            _wake.WaitOne(watchesApps ? AppInterval : Interval);
        }
    }

    private void OnDevicesChanged()
    {
        Volatile.Write(ref _devicesStale, 1);
        _wake.Set();
    }

    private void ApplyGains(RillSettings settings)
    {
        foreach (SourceSettings source in settings.Sources)
        {
            if (_sources.TryGetValue(source.Id, out SourceRuntime? runtime))
            {
                runtime.Channel.Gain.Target = source.Muted ? 0 : Loudness.ToGain(source.Volume);
            }
        }
        _bus.Gain.Target = settings.Muted ? 0 : Loudness.ToGain(settings.Volume);
        _monitorGain.Target = Loudness.ToGain(settings.Monitor.Volume);
    }

    private AudioDevice? FindCable(string? preferredId)
    {
        AudioDevice[] cables = [.. _devices.Where(device => device is { Flow: DeviceFlow.Render, IsVirtualCable: true })];
        return cables.FirstOrDefault(device => device.Id == preferredId)
            // Newer VB-CABLE versions add a 16-channel entry next to the normal one.
            ?? cables.FirstOrDefault(device => !device.Name.Contains("16", StringComparison.Ordinal))
            ?? cables.FirstOrDefault();
    }

    private AudioDevice? FindRecordingSide(AudioDevice cable) =>
        _devices.FirstOrDefault(device => device.Flow == DeviceFlow.Capture && device.Adapter == cable.Adapter);

    private CableState ReconcileCable(AudioDevice? cable)
    {
        if (cable is null)
        {
            _cable.Close();
            return CableState.NotInstalled;
        }
        _cable.Ensure(cable.Id, () => _backend.Render(cable.Id, _bus.Render));
        return _cable.IsRunning ? CableState.Running : CableState.Failed;
    }

    private SourceStatus ReconcileMonitor(MonitorSettings settings, bool mixRunning)
    {
        AudioDevice? device = settings.DeviceId is null
            ? _devices.FirstOrDefault(d => d is { Flow: DeviceFlow.Render, IsDefault: true })
            : _devices.FirstOrDefault(d => d.Flow == DeviceFlow.Render && d.Id == settings.DeviceId);

        // Playing the mix back into the cable would loop.
        bool loops = device is { IsVirtualCable: true };
        if (!settings.Enabled || !mixRunning || device is null || loops)
        {
            _bus.SetMonitor(null);
            _monitor.Close();
            return new SourceStatus(loops ? SourceState.WouldLoop : SourceState.Waiting);
        }

        _monitor.Ensure(device.Id, () =>
        {
            var buffer = new DriftBuffer(AudioFormat.Channels, BufferFrames);
            IAudioStream stream = _backend.Render(device.Id, output =>
            {
                buffer.Read(output);
                _monitorGain.Apply(output);
            });
            _bus.SetMonitor(buffer);
            return stream;
        });
        if (!_monitor.IsRunning) _bus.SetMonitor(null);
        return StatusOf(_monitor);
    }

    private void ReconcileSources(RillSettings settings, bool cableAvailable)
    {
        HashSet<Guid> wanted = [.. settings.Sources.Select(source => source.Id)];
        foreach (Guid id in _sources.Keys.Where(id => !wanted.Contains(id)).ToArray())
        {
            if (_sources.TryRemove(id, out SourceRuntime? removed)) removed.Dispose();
        }
        foreach (SourceSettings source in settings.Sources)
        {
            _sources.GetOrAdd(source.Id, _ => new SourceRuntime(_time));
        }

        HashSet<string> executables = settings.Sources
            .Where(source => source.Kind == SourceKind.App)
            .Select(source => source.Target!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        ILookup<string, int>? processes =
            cableAvailable && executables.Count > 0 ? _backend.FindAppProcesses(executables) : null;

        foreach (SourceSettings source in settings.Sources)
        {
            SourceRuntime runtime = _sources[source.Id];
            // Without a cable nobody would hear the source, so do not listen at all.
            runtime.Status = cableAvailable
                ? ReconcileSource(source, runtime, processes)
                : Stop(runtime, SourceState.Starting);
        }
        _bus.SetChannels(settings.Sources.Select(source => _sources[source.Id].Channel));
    }

    private SourceStatus ReconcileSource(SourceSettings source, SourceRuntime runtime, ILookup<string, int>? processes)
    {
        switch (source.Kind)
        {
            case SourceKind.System:
                return runtime.Run([("system", _backend.CaptureSystem)], BufferFrames);

            case SourceKind.App:
                (string, Func<CaptureSink, IAudioStream>)[] targets =
                [
                    .. (processes?[source.Target!] ?? []).Select(processId => (
                        $"process:{processId}",
                        (Func<CaptureSink, IAudioStream>)(sink => _backend.CaptureProcess(processId, sink)))),
                ];
                return targets.Length == 0 ? Stop(runtime, SourceState.Waiting) : runtime.Run(targets, BufferFrames);

            default:
                AudioDevice? device = _devices.FirstOrDefault(d =>
                    d.Flow == DeviceFlow.Capture && (source.Target is null ? d.IsDefault : d.Id == source.Target));
                if (device is null) return Stop(runtime, SourceState.Waiting);
                if (device.IsVirtualCable) return Stop(runtime, SourceState.WouldLoop);
                return runtime.Run([(device.Id, sink => _backend.CaptureDevice(device.Id, sink))], BufferFrames);
        }
    }

    private static SourceStatus Stop(SourceRuntime runtime, SourceState state)
    {
        runtime.Run([], BufferFrames);
        return new SourceStatus(state);
    }

    private static SourceStatus StatusOf(StreamSlot slot) => slot.IsRunning
        ? new SourceStatus(SourceState.Running)
        : new SourceStatus(SourceState.Failed, slot.Fault);

    private void Publish(EngineStatus status)
    {
        EngineStatus previous = Volatile.Read(ref _status);
        bool same = previous with { Sources = status.Sources, Devices = status.Devices } == status
            && previous.Devices.SequenceEqual(status.Devices)
            && previous.Sources.Count == status.Sources.Count
            && status.Sources.All(pair => previous.Sources.TryGetValue(pair.Key, out SourceStatus old) && old == pair.Value);
        if (same) return;
        Volatile.Write(ref _status, status);
        StatusChanged?.Invoke(status);
    }

    /// <summary>The streams that feed one source.</summary>
    private sealed class SourceRuntime(TimeProvider time) : IDisposable
    {
        private readonly Dictionary<string, (StreamSlot Slot, DriftBuffer Buffer)> _streams = [];

        public MixChannel Channel { get; } = new();
        public long Glitches => _streams.Values.Sum(stream => stream.Slot.Glitches);
        public SourceStatus Status { get; set; }

        public SourceStatus Run(IReadOnlyList<(string Key, Func<CaptureSink, IAudioStream> Open)> targets, int bufferFrames)
        {
            foreach (string key in _streams.Keys.Except(targets.Select(target => target.Key)).ToArray())
            {
                _streams.Remove(key, out var gone);
                gone.Slot.Dispose();
            }
            foreach ((string key, Func<CaptureSink, IAudioStream> open) in targets)
            {
                if (!_streams.TryGetValue(key, out var stream))
                {
                    stream = (new StreamSlot(time), new DriftBuffer(AudioFormat.Channels, bufferFrames));
                    _streams[key] = stream;
                }
                DriftBuffer buffer = stream.Buffer;
                stream.Slot.Ensure(key, () => open(buffer.Write));
            }
            Channel.SetInputs(_streams.Values.Select(stream => stream.Buffer));

            if (_streams.Count == 0) return default;
            StreamSlot? running = _streams.Values.Select(stream => stream.Slot).FirstOrDefault(slot => slot.IsRunning);
            return StatusOf(running ?? _streams.Values.First().Slot);
        }

        public void Dispose() => Run([], 0);
    }
}
