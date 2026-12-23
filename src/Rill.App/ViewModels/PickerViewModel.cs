using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rill.App.Localization;
using Rill.Core;
using Rill.Core.Engine;
using Rill.Core.Settings;

namespace Rill.App.ViewModels;

/// <summary>Something that can be added to the mix.</summary>
public sealed record PickerItem(SourceSettings Source, string Name, string? Detail, byte[]? IconPng, bool IsAdded)
{
    public Bitmap? Icon { get; } = IconStore.Decode(IconPng);
    public bool HasIcon => Icon is not null;
    public bool ShowsMicrophone => Icon is null && Source.Kind == SourceKind.Input;
    public bool ShowsApp => Icon is null && Source.Kind == SourceKind.App;
    public bool ShowsSystem => Source.Kind == SourceKind.System;
    public bool CanAdd => !IsAdded;
}

public sealed record PickerGroup(string Title, IReadOnlyList<PickerItem> Items);

/// <summary>The panel for adding a source.</summary>
public sealed partial class PickerViewModel(MainViewModel owner, IAudioBackend backend) : ObservableObject
{
    private IReadOnlyList<AudioApp> _apps = [];

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<PickerGroup> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool HasNoMatches => !IsLoading && Groups.Count == 0;

    /// <summary>Lists what is there right now. Call it each time the panel opens.</summary>
    public async Task RefreshAsync()
    {
        Search = "";
        IsLoading = true;
        Rebuild();
        try
        {
            _apps = await Task.Run(backend.GetApps);
        }
        catch (Exception exception)
        {
            // The list is a convenience; devices can still be picked.
            Journal.Write(exception.ToString());
            _apps = [];
        }
        IsLoading = false;
        Rebuild();
    }

    partial void OnSearchChanged(string value) => Rebuild();

    [RelayCommand]
    private void Add(PickerItem item)
    {
        owner.Add(item);
        Rebuild();
    }

    private void Rebuild()
    {
        IReadOnlyList<SourceSettings> existing = owner.CurrentSources;
        bool IsAdded(SourceKind kind, string? target) => existing.Any(source =>
            source.Kind == kind && string.Equals(source.Target, target, StringComparison.OrdinalIgnoreCase));

        IEnumerable<PickerItem> apps = _apps.Select(app => new PickerItem(
            new SourceSettings { Kind = SourceKind.App, Target = app.Executable, Name = app.Name },
            app.Name,
            app.IsPlaying ? Text.Get("Playing") : null,
            app.IconPng,
            IsAdded(SourceKind.App, app.Executable)));

        AudioDevice[] inputs = [.. owner.Devices.Where(device => device is { Flow: DeviceFlow.Capture, IsVirtualCable: false })];
        IEnumerable<PickerItem> microphones = inputs
            .Select(device => new PickerItem(
                new SourceSettings { Kind = SourceKind.Input, Target = device.Id, Name = device.Name },
                device.Name,
                null,
                null,
                IsAdded(SourceKind.Input, device.Id)))
            .Prepend(new PickerItem(
                new SourceSettings { Kind = SourceKind.Input },
                Text.Get("DefaultInput"),
                inputs.FirstOrDefault(device => device.IsDefault)?.Name,
                null,
                IsAdded(SourceKind.Input, null)));

        PickerItem[] system =
        [
            new(new SourceSettings { Kind = SourceKind.System },
                Text.Get("SystemSound"), Text.Get("SystemSoundHint"), null, IsAdded(SourceKind.System, null)),
        ];

        Groups =
        [
            .. new[]
            {
                new PickerGroup(Text.Get("GroupApps"), Matching(apps)),
                new PickerGroup(Text.Get("GroupInputs"), Matching(microphones)),
                new PickerGroup(Text.Get("GroupSystem"), Matching(system)),
            }.Where(group => group.Items.Count > 0),
        ];
        OnPropertyChanged(nameof(HasNoMatches));
    }

    private PickerItem[] Matching(IEnumerable<PickerItem> items) =>
        [.. items.Where(item => item.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase))];
}
