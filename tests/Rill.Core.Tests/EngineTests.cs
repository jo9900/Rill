using Rill.Core.Engine;
using Rill.Core.Settings;

namespace Rill.Core.Tests;

public sealed class EngineTests : IDisposable
{
    private static readonly SourceSettings Mic = new() { Kind = SourceKind.Input };
    private static readonly SourceSettings Browser = new() { Kind = SourceKind.App, Target = "Chrome.exe" };

    private readonly FakeBackend _backend = new();
    private readonly FakeTime _time = new();
    private readonly MixEngine _engine;

    public EngineTests() => _engine = new MixEngine(_backend, _time);

    public void Dispose() => _engine.Dispose();

    private EngineStatus Apply(params SourceSettings[] sources) => Apply(new RillSettings { Sources = sources });

    private EngineStatus Apply(RillSettings settings)
    {
        _engine.Apply(settings);
        _engine.Reconcile();
        return _engine.Status;
    }

    private EngineStatus Step()
    {
        _engine.Reconcile();
        return _engine.Status;
    }

    [Fact]
    public void Sends_the_microphone_to_the_stereo_cable()
    {
        EngineStatus status = Apply(Mic);
        Assert.Equal(CableState.Running, status.Cable);
        Assert.Equal(FakeBackend.CableOut, status.CableOutput);
        Assert.Equal(SourceState.Running, status.Sources[Mic.Id].State);
        Assert.Equal(["cable-in", "mic"], _backend.Open.Keys.Order());

        float[] output = [];
        for (int i = 0; i < 20; i++)
        {
            _backend.Open["mic"].Deliver(0.5f);
            output = _backend.Open["cable-in"].Pull();
        }
        Assert.Equal(0.5f, output[^1], 0.001f);
        Assert.Equal(0.5f, _engine.TakeSourceLevel(Mic.Id), 0.001f);
    }

    [Fact]
    public void Listens_to_nothing_while_the_cable_is_missing()
    {
        _backend.Devices.RemoveAll(device => device.IsVirtualCable);
        Assert.Equal(CableState.NotInstalled, Apply(Mic).Cable);
        Assert.Empty(_backend.Open);

        _backend.Devices.AddRange([FakeBackend.CableIn, FakeBackend.CableOut]);
        _backend.RaiseDevicesChanged();
        Assert.Equal(CableState.Running, Step().Cable);
        Assert.Contains("mic", _backend.Open.Keys);
    }

    [Fact]
    public void Follows_an_app_as_it_opens_restarts_and_closes()
    {
        Assert.Equal(SourceState.Waiting, Apply(Browser).Sources[Browser.Id].State);

        _backend.Processes.AddRange([("chrome.exe", 10), ("chrome.exe", 11)]);
        Assert.Equal(SourceState.Running, Step().Sources[Browser.Id].State);
        Assert.Equal(["cable-in", "process 10", "process 11"], _backend.Open.Keys.Order());

        _backend.Processes.Clear();
        _backend.Processes.Add(("chrome.exe", 12));
        Step();
        Assert.Equal(["cable-in", "process 12"], _backend.Open.Keys.Order());

        _backend.Processes.Clear();
        Assert.Equal(SourceState.Waiting, Step().Sources[Browser.Id].State);
    }

    [Fact]
    public void Refuses_to_feed_the_cable_into_itself()
    {
        _backend.Devices.Remove(FakeBackend.Microphone);
        _backend.Devices.Remove(FakeBackend.CableOut);
        _backend.Devices.Add(FakeBackend.CableOut with { IsDefault = true });
        Assert.Equal(SourceState.WouldLoop, Apply(Mic).Sources[Mic.Id].State);

        EngineStatus status = Apply(new RillSettings { Monitor = new MonitorSettings { Enabled = true, DeviceId = "cable-in" } });
        Assert.Equal(SourceState.WouldLoop, status.Monitor.State);
        Assert.Equal(["cable-in"], _backend.Open.Keys);
    }

    [Fact]
    public void Retries_a_failed_source_after_a_pause()
    {
        _backend.Refuse["mic"] = AudioFault.AccessDenied;
        Assert.Equal(new SourceStatus(SourceState.Failed, AudioFault.AccessDenied), Apply(Mic).Sources[Mic.Id]);
        int attempts = _backend.Attempts;
        Step();
        Assert.Equal(attempts, _backend.Attempts);

        _backend.Refuse.Clear();
        _time.Advance(3);
        Assert.Equal(SourceState.Running, Step().Sources[Mic.Id].State);
    }

    [Fact]
    public void Reopens_a_stream_that_broke()
    {
        Apply(Mic);
        FakeStream first = _backend.Open["mic"];
        first.Fault = AudioFault.DeviceLost;
        Assert.Equal(SourceState.Failed, Step().Sources[Mic.Id].State);
        _time.Advance(3);
        Step();
        Assert.NotSame(first, _backend.Open["mic"]);
    }

    [Fact]
    public void Follows_the_default_microphone()
    {
        Apply(Mic);
        _backend.Devices.Remove(FakeBackend.Microphone);
        _backend.Devices.Add(FakeBackend.Microphone with { IsDefault = false });
        _backend.Devices.Add(FakeBackend.Microphone with { Id = "headset" });
        _backend.RaiseDevicesChanged();
        Step();
        Assert.Equal(["cable-in", "headset"], _backend.Open.Keys.Order());
    }

    [Fact]
    public void Plays_the_mix_on_the_monitor()
    {
        var settings = new RillSettings { Sources = [Mic], Monitor = new MonitorSettings { Enabled = true } };
        Assert.Equal(SourceState.Running, Apply(settings).Monitor.State);
        float[] heard = [];
        for (int i = 0; i < 30; i++)
        {
            _backend.Open["mic"].Deliver(0.5f);
            _backend.Open["cable-in"].Pull();
            heard = _backend.Open["speakers"].Pull();
        }
        Assert.Equal(0.5f, heard[^1], 0.001f);

        Apply(settings with { Monitor = new MonitorSettings() });
        Assert.DoesNotContain("speakers", _backend.Open.Keys);
    }

    [Fact]
    public void Warns_when_windows_plays_into_the_cable()
    {
        Assert.False(Apply(Mic).CableIsDefaultOutput);
        _backend.Devices.Remove(FakeBackend.CableIn);
        _backend.Devices.Add(FakeBackend.CableIn with { IsDefault = true });
        _backend.RaiseDevicesChanged();
        Assert.True(Step().CableIsDefaultOutput);
        Assert.False(Step().CableIsDefaultInput);

        _backend.SetDefaultDevice(FakeBackend.Speakers.Id);
        _backend.SetDefaultDevice(FakeBackend.CableOut.Id);
        EngineStatus status = Step();
        Assert.False(status.CableIsDefaultOutput);
        Assert.True(status.CableIsDefaultInput);
    }

    [Fact]
    public void Reports_only_changes()
    {
        int reports = 0;
        _engine.StatusChanged += _ => reports++;
        Apply(Mic);
        Step();
        Step();
        Assert.Equal(1, reports);
        Apply();
        Assert.Equal(2, reports);
        Assert.Equal(["cable-in"], _backend.Open.Keys);
    }
}
