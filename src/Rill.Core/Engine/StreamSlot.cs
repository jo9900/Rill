namespace Rill.Core.Engine;

/// <summary>
/// Holds one stream and keeps it matched to what is wanted: opens it, replaces
/// it when its target changes, and retries after a failure.
/// </summary>
internal sealed class StreamSlot(TimeProvider time) : IDisposable
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    private IAudioStream? _stream;
    private string? _key;
    private long _failedAt;

    public AudioFault Fault { get; private set; }
    public bool IsRunning => _stream is not null;

    /// <summary>Audio the open stream has lost.</summary>
    public long Glitches => _stream?.Glitches ?? 0;

    /// <returns>True when a new stream was opened.</returns>
    public bool Ensure(string key, Func<IAudioStream> open)
    {
        if (_key != key)
        {
            Close();
            _key = key;
        }
        if (_stream is { Fault: not AudioFault.None } broken) Fail(broken.Fault);
        if (_stream is not null) return false;
        if (Fault != AudioFault.None && time.GetElapsedTime(_failedAt) < RetryDelay) return false;

        try
        {
            _stream = open();
            Fault = AudioFault.None;
            return true;
        }
        catch (AudioBackendException exception)
        {
            Journal.Write($"{key}: {exception.Message}");
            Fail(exception.Fault);
            return false;
        }
    }

    public void Close()
    {
        _stream?.Dispose();
        _stream = null;
        _key = null;
        Fault = AudioFault.None;
    }

    public void Dispose() => Close();

    private void Fail(AudioFault fault)
    {
        _stream?.Dispose();
        _stream = null;
        Fault = fault;
        _failedAt = time.GetTimestamp();
    }
}
