using System.Runtime.InteropServices;
using Rill.Core.Engine;
using Rill.Windows.Interop;
using static Rill.Windows.ComResult;

namespace Rill.Windows;

public sealed class WindowsAudioBackend : IAudioBackend
{
    private const uint ActiveDevices = 0x1;
    private const uint AllContexts = 0x17;
    private const uint ReadAccess = 0;

    // Parts of Windows that own windows or audio sessions but are not apps.
    // Capturing Explorer would also capture everything started from it.
    private static readonly HashSet<string> NotApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe", "SystemSettings.exe", "audiodg.exe",
        "ShellExperienceHost.exe", "StartMenuExperienceHost.exe", "SearchHost.exe", "svchost.exe", "[System Process]",
    };

    private readonly HashSet<int> _players = [];
    private readonly IMMDeviceEnumerator _enumerator = CreateEnumerator();
    private readonly NotificationClient _notifications;

    public WindowsAudioBackend()
    {
        _notifications = new NotificationClient(this);
        Check(_enumerator.RegisterEndpointNotificationCallback(_notifications), "RegisterEndpointNotificationCallback");
    }

    public event Action? DevicesChanged;

    public IReadOnlyList<AudioDevice> GetDevices()
    {
        IMMDeviceEnumerator enumerator = CreateEnumerator();
        var devices = new List<AudioDevice>();
        foreach (EDataFlow flow in (EDataFlow[])[EDataFlow.Render, EDataFlow.Capture])
        {
            string? defaultId = null;
            if (enumerator.GetDefaultAudioEndpoint(flow, ERole.Console, out IMMDevice defaultDevice) >= 0)
            {
                Check(defaultDevice.GetId(out defaultId), "GetId");
            }
            foreach (IMMDevice device in ActiveEndpoints(enumerator, flow))
            {
                if (Describe(device, flow, defaultId) is { } described) devices.Add(described);
            }
        }
        return devices;
    }

    public void SetDefaultDevice(string deviceId)
    {
        AudioDevice device = GetDevices().FirstOrDefault(d => d.Id == deviceId)
            ?? throw new AudioBackendException(AudioFault.DeviceLost, "The device is gone");
        EDataFlow flow = device.Flow == DeviceFlow.Render ? EDataFlow.Render : EDataFlow.Capture;
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            Check(policy.SetDefaultEndpoint(deviceId, ERole.Console), "SetDefaultEndpoint");
            Check(policy.SetDefaultEndpoint(deviceId, ERole.Multimedia), "SetDefaultEndpoint");

            // Someone may have picked a headset for calls on purpose.
            bool callsUseCable = CreateEnumerator().GetDefaultAudioEndpoint(flow, ERole.Communications, out IMMDevice calls) >= 0
                && Describe(calls, flow, null) is { IsVirtualCable: true };
            if (callsUseCable) Check(policy.SetDefaultEndpoint(deviceId, ERole.Communications), "SetDefaultEndpoint");
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException)
        {
            throw new AudioBackendException(AudioFault.Unsupported, exception.Message);
        }
    }

    private static AudioDevice? Describe(IMMDevice device, EDataFlow flow, string? defaultId)
    {
        // A device can vanish while it is being read.
        if (device.GetId(out string id) < 0 || device.OpenPropertyStore(ReadAccess, out IPropertyStore store) < 0) return null;
        return new AudioDevice(
            id,
            ReadString(store, PropertyKey.FriendlyName),
            ReadString(store, PropertyKey.AdapterName),
            flow == EDataFlow.Render ? DeviceFlow.Render : DeviceFlow.Capture,
            id == defaultId);
    }

    public IReadOnlyList<AudioApp> GetApps()
    {
        Dictionary<int, ProcessInfo> processes = [];
        foreach (ProcessInfo process in ProcessList.Snapshot()) processes[process.Id] = process;
        Dictionary<int, bool> sessions = GetSessions();

        return
        [
            .. ProcessList.WithWindows().Union(sessions.Keys)
                .Where(id => id != 0 && id != Environment.ProcessId && processes.ContainsKey(id))
                .GroupBy(id => processes[id].Executable, StringComparer.OrdinalIgnoreCase)
                .Where(group => !NotApps.Contains(group.Key))
                .Select(group =>
                {
                    string? path = group.Select(ProcessList.PathOf).FirstOrDefault(found => found is not null);
                    return new AudioApp(
                        group.Key,
                        path is null ? Path.GetFileNameWithoutExtension(group.Key) : ProcessList.DisplayName(path),
                        group.Any(id => sessions.GetValueOrDefault(id)),
                        path is null ? null : ProcessList.IconPng(path));
                })
                .OrderByDescending(app => app.IsPlaying)
                .ThenBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    public ILookup<string, int> FindAppProcesses(IReadOnlySet<string> executables)
    {
        List<ProcessInfo> processes = ProcessList.Snapshot();
        lock (_players)
        {
            // A process that played once will play again, and waiting for it
            // to show up a second time would cut off the start of the sound.
            _players.IntersectWith(processes.Select(process => process.Id));
            try
            {
                _players.UnionWith(GetSessions().Keys);
            }
            catch (Exception exception) when (exception is COMException or AudioBackendException)
            {
                // Devices come and go; the next round reads them again.
            }
            return ProcessList.Targets(processes, executables, _players);
        }
    }

    public IAudioStream CaptureProcess(int processId, CaptureSink sink) =>
        new CaptureStream(() => ProcessLoopback.Activate(processId, exclude: false), StreamFlags.Loopback, sink);

    public IAudioStream CaptureSystem(CaptureSink sink) =>
        new CaptureStream(() => ProcessLoopback.Activate(Environment.ProcessId, exclude: true), StreamFlags.Loopback, sink);

    public IAudioStream CaptureDevice(string deviceId, CaptureSink sink) =>
        new CaptureStream(() => ActivateDevice(deviceId), StreamFlags.AutoConvertPcm | StreamFlags.SourceDefaultQuality, sink);

    public IAudioStream Render(string deviceId, RenderSource source) =>
        new RenderStream(() => ActivateDevice(deviceId), source);

    public void Dispose() => _enumerator.UnregisterEndpointNotificationCallback(_notifications);

    private static IMMDeviceEnumerator CreateEnumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    private static IAudioClient ActivateDevice(string id)
    {
        Check(CreateEnumerator().GetDevice(id, out IMMDevice device), "GetDevice");
        Check(device.Activate(typeof(IAudioClient).GUID, AllContexts, 0, out object client), "Activate");
        return (IAudioClient)client;
    }

    private static IEnumerable<IMMDevice> ActiveEndpoints(IMMDeviceEnumerator enumerator, EDataFlow flow)
    {
        Check(enumerator.EnumAudioEndpoints(flow, ActiveDevices, out IMMDeviceCollection collection), "EnumAudioEndpoints");
        Check(collection.GetCount(out uint count), "GetCount");
        for (uint i = 0; i < count; i++)
        {
            if (collection.Item(i, out IMMDevice device) >= 0) yield return device;
        }
    }

    private static string ReadString(IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(key, out PropVariant value) < 0) return "";
        try
        {
            return value.Type == PropVariant.TypeString ? Marshal.PtrToStringUni(value.String) ?? "" : "";
        }
        finally
        {
            _ = NativeMethods.PropVariantClear(ref value);
        }
    }

    /// <summary>Processes with an audio session, and whether they are playing right now.</summary>
    internal static Dictionary<int, bool> GetSessions()
    {
        var playing = new Dictionary<int, bool>();
        foreach (IMMDevice device in ActiveEndpoints(CreateEnumerator(), EDataFlow.Render))
        {
            if (device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out object manager) < 0) continue;
            if (((IAudioSessionManager2)manager).GetSessionEnumerator(out IAudioSessionEnumerator sessions) < 0) continue;
            if (sessions.GetCount(out int count) < 0) continue;
            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out object session) < 0) continue;
                var control = (IAudioSessionControl2)session;
                if (control.GetProcessId(out uint processId) < 0 || control.GetState(out int state) < 0) continue;
                playing[(int)processId] = playing.GetValueOrDefault((int)processId) || state == 1;
            }
        }
        return playing;
    }

    [ComVisible(true)]
    private sealed class NotificationClient(WindowsAudioBackend owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string id, uint state) => owner.DevicesChanged?.Invoke();
        public void OnDeviceAdded(string id) => owner.DevicesChanged?.Invoke();
        public void OnDeviceRemoved(string id) => owner.DevicesChanged?.Invoke();
        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? id) => owner.DevicesChanged?.Invoke();

        public void OnPropertyValueChanged(string id, PropertyKey key)
        {
            // Fires for many internal settings; only a new name matters.
            if (key.Format == PropertyKey.FriendlyName.Format) owner.DevicesChanged?.Invoke();
        }
    }
}
