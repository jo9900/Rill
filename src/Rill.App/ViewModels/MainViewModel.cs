using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rill.App.Localization;
using Rill.Core;
using Rill.Core.Engine;
using Rill.Core.Settings;

namespace Rill.App.ViewModels;

/// <summary>An output that can play the mix. A null id follows the Windows default.</summary>
public sealed record OutputChoice(string? Id, string Name);

/// <summary>A real device that Windows could use by default.</summary>
public sealed record DeviceChoice(string Id, string Name);

/// <summary>A language of the interface. A null code follows Windows.</summary>
public sealed record LanguageChoice(string? Code, string Name);

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const string DownloadPage = "https://vb-audio.com/Cable/";
    private const string SoundSettings = "ms-settings:sound";
    private const double MeterFall = 0.035;

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    // Sources take these in order. Chosen to stay apart in light and dark.
    private static readonly Color[] Palette =
    [
        Color.Parse("#2FBF9F"), Color.Parse("#4C93F0"), Color.Parse("#F0983C"),
        Color.Parse("#D868A8"), Color.Parse("#8E7CF0"), Color.Parse("#C2A92B"),
    ];

    private readonly MixEngine _engine;
    private readonly SettingsStore _store;
    private readonly IconStore _icons;
    private readonly DispatcherTimer _saveTimer;
    private readonly IAudioBackend _backend;
    private RillSettings _settings;
    private EngineStatus _status;
    private string? _fixOutputId;
    private string? _fixInputId;

    public MainViewModel(MixEngine engine, IAudioBackend backend, SettingsStore store, IconStore icons, IDesktop desktop)
    {
        _engine = engine;
        _backend = backend;
        _store = store;
        _icons = icons;
        _settings = store.Load();
        _status = engine.Status;
        Desktop = desktop;
        Text.Use(_settings.Language);
        Languages =
        [
            new LanguageChoice(null, Text.Get("LanguageAuto")),
            new LanguageChoice("zh-Hans", Text.Get("LanguageChinese")),
            new LanguageChoice("en", Text.Get("LanguageEnglish")),
        ];
        Picker = new PickerViewModel(this, backend);
        _saveTimer = new DispatcherTimer(SaveDelay, DispatcherPriority.Background, (_, _) => SaveNow());
        _saveTimer.Stop();
        RebuildSources();
        RebuildOutputs();
        _engine.StatusChanged += OnStatusChanged;
        _engine.Apply(_settings);
    }

    /// <summary>The window has to be built again in another language.</summary>
    public event Action? LanguageChanged;

    public IDesktop Desktop { get; }
    public PickerViewModel Picker { get; }
    public ObservableCollection<SourceViewModel> Sources { get; } = [];
    public bool HasNoSources => Sources.Count == 0;

    internal IReadOnlyList<SourceSettings> CurrentSources => _settings.Sources;
    internal IReadOnlyList<AudioDevice> Devices => _status.Devices;

    // The cable

    public bool NeedsSetup => _status.Cable == CableState.NotInstalled;
    public bool ShowsMixer => !NeedsSetup;
    // Windows uses the cable in place of the user's own devices

    // Names that suggest something people listen with, ahead of screens and the like.
    private static readonly string[] ListeningWords =
        ["speaker", "headphone", "headset", "earphone", "\u626C\u58F0\u5668", "\u8033\u673A", "\u97F3\u7BB1"];

    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> FixOutputs { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DeviceChoice> FixInputs { get; private set; } = [];

    [ObservableProperty]
    public partial bool FixFailed { get; private set; }

    public DeviceChoice? FixOutput
    {
        get => FixOutputs.FirstOrDefault(choice => choice.Id == _fixOutputId) ?? FixOutputs.FirstOrDefault();
        set => _fixOutputId = value?.Id ?? _fixOutputId;
    }

    public DeviceChoice? FixInput
    {
        get => FixInputs.FirstOrDefault(choice => choice.Id == _fixInputId) ?? FixInputs.FirstOrDefault();
        set => _fixInputId = value?.Id ?? _fixInputId;
    }

    public bool HasRealMicrophone => FixInputs.Count > 0;
    public bool ShowsFixOutput => _status.CableIsDefaultOutput && FixOutputs.Count > 0;
    public bool ShowsNoOutput => _status.CableIsDefaultOutput && FixOutputs.Count == 0;
    public bool ShowsFixInput => _status.CableIsDefaultInput && HasRealMicrophone;
    public bool CanApplyFix => ShowsFixOutput || ShowsFixInput;
    public bool NeedsFix => ShowsMixer && (_status.CableIsDefaultOutput || ShowsFixInput);

    /// <summary>One thing at a time: the explanation waits until the devices are right.</summary>
    public bool ShowsGuide => ShowsMixer && !NeedsFix && !_settings.GuideDismissed;
    public string MicrophoneName => _status.CableOutput?.Name ?? "CABLE Output";
    public bool IsLive => _status.Cable == CableState.Running && !IsMuted;
    public bool HasFailed => _status.Cable == CableState.Failed;

    public string MixStatusText => _status.Cable switch
    {
        CableState.Failed => Text.Get("MixFailed"),
        CableState.Running => Text.Get(IsMuted ? "MixMuted" : Level > 0 ? "MixLive" : "MixQuiet"),
        _ => Text.Get("MixStarting"),
    };

    // The mix

    [ObservableProperty]
    public partial double Level { get; private set; }

    public bool IsMuted => _settings.Muted;
    public string MuteLabel => Text.Get(IsMuted ? "Unmute" : "Mute");
    public string VolumeText => $"{_settings.Volume}%";

    public double Volume
    {
        get => _settings.Volume;
        set => Change(_settings with { Volume = Loudness.Clamp((int)Math.Round(value)) });
    }

    // Listening

    [ObservableProperty]
    public partial IReadOnlyList<OutputChoice> Outputs { get; private set; } = [];

    public bool MonitorEnabled
    {
        get => _settings.Monitor.Enabled;
        set => Change(_settings with { Monitor = _settings.Monitor with { Enabled = value } });
    }

    public double MonitorVolume
    {
        get => _settings.Monitor.Volume;
        set => Change(_settings with
        {
            Monitor = _settings.Monitor with { Volume = Loudness.Clamp((int)Math.Round(value)) },
        });
    }

    public OutputChoice? MonitorOutput
    {
        get => Outputs.FirstOrDefault(output => output.Id == _settings.Monitor.DeviceId) ?? Outputs.FirstOrDefault();
        set
        {
            // The list reports null for a moment while it is replaced.
            if (value is not null) Change(_settings with { Monitor = _settings.Monitor with { DeviceId = value.Id } });
        }
    }

    public string? MonitorProblem => !MonitorEnabled ? null : _status.Monitor.State switch
    {
        SourceState.WouldLoop => Text.Get("MonitorLoop"),
        SourceState.Failed => Text.Get("MonitorFailed"),
        _ => null,
    };

    // Settings

    public IReadOnlyList<LanguageChoice> Languages { get; }

    public LanguageChoice Language
    {
        get => Languages.FirstOrDefault(language => language.Code == _settings.Language) ?? Languages[0];
        set
        {
            if (value is null || value.Code == _settings.Language) return;
            Change(_settings with { Language = value.Code });
            Text.Use(value.Code);
            LanguageChanged?.Invoke();
        }
    }

    public bool StartsAtLogin
    {
        get => Desktop.StartsAtLogin;
        set
        {
            Desktop.StartsAtLogin = value;
            OnPropertyChanged();
        }
    }

    public string Version { get; } = $"Rill {typeof(MainViewModel).Assembly.GetName().Version?.ToString(3)}";

    public void Dispose()
    {
        _engine.StatusChanged -= OnStatusChanged;
        if (_saveTimer.IsEnabled) SaveNow();
    }

    /// <summary>Moves the meters. Called about 30 times a second while the window is visible.</summary>
    public void UpdateLevels()
    {
        bool heard = Level > 0;
        Level = Next(Level, _engine.TakeMixLevel());
        if (heard != Level > 0) OnPropertyChanged(nameof(MixStatusText));
        foreach (SourceViewModel source in Sources)
        {
            source.ShowLevel(Next(source.Level, _engine.TakeSourceLevel(source.Settings.Id)));
        }

        static double Next(double shown, float peak) => Math.Max(Loudness.ToMeter(peak), Math.Max(0, shown - MeterFall));
    }

    internal void Add(PickerItem item)
    {
        if (item.IconPng is not null) _icons.Save(item.Source.Target!, item.IconPng);
        Change(_settings with { Sources = [.. _settings.Sources, item.Source] });
        RebuildSources();
    }

    internal void Remove(SourceViewModel source)
    {
        Change(_settings with { Sources = [.. _settings.Sources.Where(other => other.Id != source.Settings.Id)] });
        RebuildSources();
    }

    internal void SourcesChanged() =>
        Change(_settings with { Sources = [.. Sources.Select(source => source.Settings)] });

    [RelayCommand]
    private void ToggleMute() => Change(_settings with { Muted = !_settings.Muted });

    [RelayCommand]
    private void DismissGuide() => Change(_settings with { GuideDismissed = true });

    [RelayCommand]
    private void ShowGuide() => Change(_settings with { GuideDismissed = false });

    [RelayCommand]
    private async Task FixDefaults()
    {
        string?[] devices = [ShowsFixOutput ? FixOutput?.Id : null, ShowsFixInput ? FixInput?.Id : null];
        try
        {
            await Task.Run(() =>
            {
                foreach (string? device in devices)
                {
                    if (device is not null) _backend.SetDefaultDevice(device);
                }
            });
            FixFailed = false;
        }
        catch (AudioBackendException exception)
        {
            Journal.Write($"Changing the default device: {exception.Message}");
            FixFailed = true;
        }
    }

    [RelayCommand]
    private void OpenDownloadPage() => Desktop.Open(DownloadPage);

    [RelayCommand]
    private void OpenSoundSettings() => Desktop.Open(SoundSettings);

    private void Change(RillSettings settings)
    {
        if (settings == _settings) return;
        _settings = settings;
        _engine.Apply(settings);
        _saveTimer.Stop();
        _saveTimer.Start();
        NotifyAll();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save(_settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next change tries again.
        }
    }

    private void OnStatusChanged(EngineStatus status) => Dispatcher.UIThread.Post(() => ShowStatus(status));

    private void ShowStatus(EngineStatus status)
    {
        bool devicesChanged = !status.Devices.SequenceEqual(_status.Devices);
        _status = status;
        if (devicesChanged) RebuildOutputs();
        UpdateSourceStatus();
        NotifyAll();
    }

    private void RebuildSources()
    {
        Dictionary<Guid, SourceViewModel> existing = Sources.ToDictionary(source => source.Settings.Id);
        foreach (SourceViewModel gone in Sources.Where(source => _settings.Sources.All(s => s.Id != source.Settings.Id)).ToArray())
        {
            Sources.Remove(gone);
        }
        foreach (SourceSettings source in _settings.Sources.Where(source => !existing.ContainsKey(source.Id)))
        {
            Color color = Palette.Except(Sources.Select(other => other.Color))
                .FirstOrDefault(Palette[Sources.Count % Palette.Length]);
            Sources.Add(new SourceViewModel(
                this, source, color, source.Kind == SourceKind.App ? _icons.Load(source.Target!) : null));
        }
        UpdateSourceStatus();
        OnPropertyChanged(nameof(HasNoSources));
    }

    private void UpdateSourceStatus()
    {
        bool hasApps = _settings.Sources.Any(source => source.Kind == SourceKind.App);
        foreach (SourceViewModel source in Sources)
        {
            source.Update(
                _status.Sources.GetValueOrDefault(source.Settings.Id),
                hasApps && source.Settings.Kind == SourceKind.System);
        }
    }

    private void RebuildOutputs()
    {
        AudioDevice[] real = [.. _status.Devices.Where(device => !device.IsVirtualCable)];
        Outputs =
        [
            new OutputChoice(null, Text.Get("DefaultOutput")),
            .. real.Where(device => device.Flow == DeviceFlow.Render).Select(device => new OutputChoice(device.Id, device.Name)),
        ];
        FixOutputs =
        [
            .. real.Where(device => device.Flow == DeviceFlow.Render)
                .OrderByDescending(device => ListeningWords.Any(word => device.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(device => new DeviceChoice(device.Id, device.Name)),
        ];
        FixInputs =
        [
            .. real.Where(device => device.Flow == DeviceFlow.Capture).Select(device => new DeviceChoice(device.Id, device.Name)),
        ];
    }

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(NeedsSetup));
        OnPropertyChanged(nameof(ShowsMixer));
        OnPropertyChanged(nameof(FixOutput));
        OnPropertyChanged(nameof(FixInput));
        OnPropertyChanged(nameof(HasRealMicrophone));
        OnPropertyChanged(nameof(ShowsFixOutput));
        OnPropertyChanged(nameof(ShowsNoOutput));
        OnPropertyChanged(nameof(ShowsFixInput));
        OnPropertyChanged(nameof(CanApplyFix));
        OnPropertyChanged(nameof(NeedsFix));
        OnPropertyChanged(nameof(ShowsGuide));
        OnPropertyChanged(nameof(MicrophoneName));
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(HasFailed));
        OnPropertyChanged(nameof(MixStatusText));
        OnPropertyChanged(nameof(IsMuted));
        OnPropertyChanged(nameof(MuteLabel));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeText));
        OnPropertyChanged(nameof(MonitorEnabled));
        OnPropertyChanged(nameof(MonitorVolume));
        OnPropertyChanged(nameof(MonitorOutput));
        OnPropertyChanged(nameof(MonitorProblem));
    }
}
