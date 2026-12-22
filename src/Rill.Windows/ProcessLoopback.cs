using System.Runtime.InteropServices;
using Rill.Core.Engine;
using Rill.Windows.Interop;
using static Rill.Windows.ComResult;

namespace Rill.Windows;

/// <summary>Opens the audio of one process and its children, or of everything but them.</summary>
internal static unsafe class ProcessLoopback
{
    private const string VirtualDevice = @"VAD\Process_Loopback";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static IAudioClient Activate(int processId, bool exclude)
    {
        var parameters = new ActivationParameters
        {
            Type = ActivationParameters.ProcessLoopback,
            ProcessId = (uint)processId,
            Mode = exclude ? 1 : 0,
        };
        var blob = new PropVariant
        {
            Type = PropVariant.TypeBlob,
            BlobSize = sizeof(ActivationParameters),
            BlobData = (nint)(&parameters),
        };
        var handler = new CompletionHandler();
        Check(
            NativeMethods.ActivateAudioInterfaceAsync(
                VirtualDevice, typeof(IAudioClient).GUID, blob, handler, out IActivateAudioInterfaceAsyncOperation operation),
            nameof(NativeMethods.ActivateAudioInterfaceAsync));
        if (!handler.Completed.Wait(Timeout))
        {
            throw new AudioBackendException(AudioFault.Other, "Process loopback did not activate in time");
        }
        Check(operation.GetActivateResult(out int result, out object client), "GetActivateResult");
        Check(result, "Process loopback activation");
        return (IAudioClient)client;
    }

    [ComVisible(true)]
    private sealed class CompletionHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public ManualResetEventSlim Completed { get; } = new();

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => Completed.Set();
    }
}
