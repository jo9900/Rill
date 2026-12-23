using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rill.App.Localization;
using Rill.Core.Engine;
using Rill.Core.Settings;

namespace Rill.App.ViewModels;

/// <summary>One card in the list of sources.</summary>
public sealed partial class SourceViewModel : ObservableObject
{
    private const string MicrophonePrivacy = "ms-settings:privacy-microphone";

    private readonly MainViewModel _owner;
    private SourceStatus _status;
    private bool _doubled;

    public SourceViewModel(MainViewModel owner, SourceSettings settings, Color color, Bitmap? icon)
    {
        _owner = owner;
        Settings = settings;
        Color = color;
        Brush = new SolidColorBrush(color);
        Icon = icon;
    }

    public SourceSettings Settings { get; private set; }

    /// <summary>The color of this source's stream, meter and icon.</summary>
    public Color Color { get; }

    public IBrush Brush { get; }
    public Bitmap? Icon { get; }
    public bool HasIcon => Icon is not null;
    public bool ShowsMicrophone => Icon is null && Settings.Kind == SourceKind.Input;
    public bool ShowsApp => Icon is null && Settings.Kind == SourceKind.App;
    public bool ShowsSystem => Icon is null && Settings.Kind == SourceKind.System;

    public string Name => Settings switch
    {
        { Kind: SourceKind.System } => Text.Get("SystemSound"),
        { Kind: SourceKind.Input, Target: null } => Text.Get("DefaultInput"),
        _ => Settings.Name,
    };

    [ObservableProperty]
    public partial double Level { get; private set; }

    public bool IsLive => _status.State == SourceState.Running;
    public bool IsMuted => Settings.Muted;

    /// <summary>True when the user has to do something.</summary>
    public bool NeedsAttention => _doubled || _status.State is SourceState.WouldLoop or SourceState.Failed;

    public bool CanFix => _status.Fault == AudioFault.AccessDenied;

    public string StatusText => _status switch
    {
        { State: SourceState.WouldLoop } => Text.Get(_owner.HasRealMicrophone ? "StateLoop" : "StateNoMic"),
        { State: SourceState.Failed } => FaultText(_status.Fault),
        { State: SourceState.Waiting } =>
            Text.Get(Settings.Kind == SourceKind.App ? "StateWaitingApp" : "StateWaitingDevice"),
        _ when IsMuted => Text.Get("StateMuted"),
        _ when _doubled => Text.Get("StateDoubled"),
        { State: SourceState.Running } => Text.Get(
            HasSound ? "StateLive" : Settings.Kind == SourceKind.App ? "StateQuietApp" : "StateQuiet"),
        _ => Text.Get("StateStarting"),
    };

    /// <summary>False while the meter already says everything there is to say.</summary>
    public bool ShowsStatus => !(IsLive && HasSound && !IsMuted && !_doubled);

    public string MuteLabel => Text.Get(IsMuted ? "Unmute" : "Mute");
    public string VolumeText => $"{Settings.Volume}%";

    public double Volume
    {
        get => Settings.Volume;
        set => Change(Settings with { Volume = Loudness.Clamp((int)Math.Round(value)) });
    }

    internal static string FaultText(AudioFault fault) => Text.Get(fault switch
    {
        AudioFault.AccessDenied => "FaultAccess",
        AudioFault.DeviceBusy => "FaultBusy",
        AudioFault.DeviceLost => "FaultLost",
        AudioFault.Unsupported => "FaultUnsupported",
        _ => "FaultOther",
    });

    internal void Update(SourceStatus status, bool doubled)
    {
        if (_status == status && _doubled == doubled) return;
        _status = status;
        _doubled = doubled;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>True while sound arrives, so a silent source can say that it is silent.</summary>
    public bool HasSound { get; private set; }

    internal void ShowLevel(double level)
    {
        Level = level;
        if (HasSound == level > 0) return;
        HasSound = level > 0;
        OnPropertyChanged(nameof(HasSound));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ShowsStatus));
    }

    [RelayCommand]
    private void ToggleMute() => Change(Settings with { Muted = !Settings.Muted });

    [RelayCommand]
    private void Remove() => _owner.Remove(this);

    [RelayCommand]
    private void Fix() => _owner.Desktop.Open(MicrophonePrivacy);

    private void Change(SourceSettings settings)
    {
        if (settings == Settings) return;
        Settings = settings;
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeText));
        OnPropertyChanged(nameof(IsMuted));
        OnPropertyChanged(nameof(MuteLabel));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ShowsStatus));
        _owner.SourcesChanged();
    }
}
