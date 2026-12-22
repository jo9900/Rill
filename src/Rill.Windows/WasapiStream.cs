using Rill.Core.Audio;
using Rill.Core.Engine;
using Rill.Windows.Interop;
using static Rill.Windows.ComResult;

namespace Rill.Windows;

/// <summary>
/// One audio stream with a thread of its own. The constructor returns once
/// audio runs, or throws the reason why it does not.
/// </summary>
internal abstract class WasapiStream : IAudioStream
{
    protected const long BufferDuration = 200_000; // 20 ms in units of 100 ns

    private static readonly TimeSpan WaitLimit = TimeSpan.FromMilliseconds(200);

    private readonly Func<IAudioClient> _activate;
    private readonly StreamFlags _flags;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private AudioBackendException? _startError;
    private volatile bool _stopping;
    private volatile AudioFault _fault;

    protected WasapiStream(string name, Func<IAudioClient> activate, StreamFlags flags)
    {
        _activate = activate;
        _flags = flags;
        _thread = new Thread(Run) { IsBackground = true, Name = name };
    }

    public AudioFault Fault => _fault;

    public void Dispose()
    {
        _stopping = true;
        _thread.Join();
        _started.Dispose();
    }

    protected void StartAndWait()
    {
        _thread.Start();
        _started.Wait();
        if (_startError is null) return;
        Dispose();
        throw _startError;
    }

    /// <summary>Runs before the stream starts, on its thread.</summary>
    protected abstract void Prepare(IAudioClient client);

    /// <summary>Moves whatever audio is due.</summary>
    protected abstract void Transfer(IAudioClient client);

    protected static T GetService<T>(IAudioClient client) where T : class
    {
        Check(client.GetService(typeof(T).GUID, out object service), typeof(T).Name);
        return (T)service;
    }

    private void Run()
    {
        uint taskIndex = 0;
        nint priority = NativeMethods.AvSetMmThreadCharacteristicsW("Pro Audio", ref taskIndex);
        using var due = new AutoResetEvent(false);
        IAudioClient? client = null;
        try
        {
            client = _activate();
            WaveFormat format = WaveFormat.Float(AudioFormat.SampleRate, AudioFormat.Channels);
            Check(client.Initialize(0, _flags | StreamFlags.EventCallback, BufferDuration, 0, format, 0), "Initialize");
            Check(client.SetEventHandle(due.SafeWaitHandle.DangerousGetHandle()), "SetEventHandle");
            Prepare(client);
            Check(client.Start(), "Start");
            _started.Set();

            while (!_stopping)
            {
                // The wait is limited because a silent app never signals.
                due.WaitOne(WaitLimit);
                Transfer(client);
            }
        }
        catch (AudioBackendException exception)
        {
            Fail(exception);
        }
        catch (Exception exception)
        {
            Fail(new AudioBackendException(AudioFault.Other, exception.ToString()));
        }
        finally
        {
            client?.Stop();
            if (priority != 0) _ = NativeMethods.AvRevertMmThreadCharacteristics(priority);
        }
    }

    private void Fail(AudioBackendException exception)
    {
        if (_started.IsSet)
        {
            _fault = exception.Fault;
            return;
        }
        _startError = exception;
        _started.Set();
    }
}

internal sealed unsafe class CaptureStream : WasapiStream
{
    private const uint Silent = 0x2;

    private static readonly float[] Silence = new float[AudioFormat.SampleRate / 10 * AudioFormat.Channels];

    private readonly CaptureSink _sink;
    private IAudioCaptureClient? _capture;

    public CaptureStream(Func<IAudioClient> activate, StreamFlags flags, CaptureSink sink)
        : base("Rill capture", activate, flags)
    {
        _sink = sink;
        StartAndWait();
    }

    protected override void Prepare(IAudioClient client) => _capture = GetService<IAudioCaptureClient>(client);

    protected override void Transfer(IAudioClient client)
    {
        while (true)
        {
            Check(_capture!.GetNextPacketSize(out uint waiting), "GetNextPacketSize");
            if (waiting == 0) return;

            Check(_capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _), "GetBuffer");
            int samples = (int)frames * AudioFormat.Channels;
            if ((flags & Silent) == 0)
            {
                _sink(new ReadOnlySpan<float>((void*)data, samples));
            }
            else
            {
                _sink(Silence.AsSpan(0, Math.Min(samples, Silence.Length)));
            }
            Check(_capture.ReleaseBuffer(frames), "ReleaseBuffer");
        }
    }
}

internal sealed unsafe class RenderStream : WasapiStream
{
    private const uint Silent = 0x2;

    private readonly RenderSource _source;
    private IAudioRenderClient? _render;
    private uint _bufferFrames;

    public RenderStream(Func<IAudioClient> activate, RenderSource source)
        : base("Rill render", activate, StreamFlags.AutoConvertPcm | StreamFlags.SourceDefaultQuality)
    {
        _source = source;
        StartAndWait();
    }

    protected override void Prepare(IAudioClient client)
    {
        _render = GetService<IAudioRenderClient>(client);
        Check(client.GetBufferSize(out _bufferFrames), "GetBufferSize");
        // Start on silence, so the first real block is not late.
        Check(_render.GetBuffer(_bufferFrames, out _), "GetBuffer");
        Check(_render.ReleaseBuffer(_bufferFrames, Silent), "ReleaseBuffer");
    }

    protected override void Transfer(IAudioClient client)
    {
        Check(client.GetCurrentPadding(out uint queued), "GetCurrentPadding");
        uint frames = _bufferFrames - queued;
        if (frames == 0) return;
        Check(_render!.GetBuffer(frames, out nint data), "GetBuffer");
        _source(new Span<float>((void*)data, (int)frames * AudioFormat.Channels));
        Check(_render.ReleaseBuffer(frames, 0), "ReleaseBuffer");
    }
}
