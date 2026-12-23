using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Rill.App.Tests;
using Rill.App.ViewModels;
using Rill.App.Views;
using Rill.Core;
using Rill.Core.Engine;
using Rill.Core.Settings;
using Rill.Core.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace Rill.App.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal sealed class FakeDesktop : IDesktop
{
    public bool StartsAtLogin { get; set; }
    public List<string> Opened { get; } = [];
    public void Open(string uri) => Opened.Add(uri);
}

/// <summary>
/// Drives the real window with a made-up computer. Pictures go to the folder
/// in RILL_SNAPSHOTS when it is set, so that people can look at them.
/// </summary>
public sealed class WindowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rill").FullName;
    private readonly FakeBackend _backend = new();
    private readonly FakeDesktop _desktop = new();
    private readonly MixEngine _engine;
    private readonly SettingsStore _store;
    private MainViewModel? _model;

    public WindowTests()
    {
        _engine = new MixEngine(_backend, new FakeTime());
        _store = new SettingsStore(Path.Combine(_folder, "settings.json"));
    }

    public void Dispose()
    {
        _model?.Dispose();
        _engine.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private MainWindow Open(RillSettings settings)
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        _store.Save(settings);
        _model = new MainViewModel(_engine, _backend, _store, new IconStore(_folder), _desktop);
        var window = new MainWindow { DataContext = _model };
        window.Show();
        // RILL_SCALE draws everything as on a display set to that scale, such as 1.25 or 1.5.
        if (double.TryParse(Environment.GetEnvironmentVariable("RILL_SCALE"), CultureInfo.InvariantCulture, out double scale))
        {
            window.SetRenderScaling(scale);
        }
        Step();
        return window;
    }

    private void Step()
    {
        _engine.Reconcile();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Plays steady tones for a moment, so that meters and streams move.</summary>
    private void Play(params (string Stream, float Level)[] tones)
    {
        for (int i = 0; i < 20; i++)
        {
            foreach ((string stream, float level) in tones) _backend.Open[stream].Deliver(level);
            _backend.Open["cable-in"].Pull();
        }
    }

    private static void Snapshot(MainWindow window, string name)
    {
        window.ShowFrame();
        Dispatcher.UIThread.RunJobs();
        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("RILL_SNAPSHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    private static RillSettings Mixed(string language) => new()
    {
        Language = language,
        Sources =
        [
            new SourceSettings { Kind = SourceKind.Input },
            new SourceSettings { Kind = SourceKind.App, Target = "spotify.exe", Name = "Spotify", Volume = 60 },
            new SourceSettings { Kind = SourceKind.App, Target = "game.exe", Name = "Hollow Knight" },
            new SourceSettings { Kind = SourceKind.App, Target = "chrome.exe", Name = "Google Chrome", Muted = true },
        ],
    };

    [AvaloniaTheory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    public void Shows_a_running_mix(string language)
    {
        _backend.Processes.AddRange([("spotify.exe", 1), ("chrome.exe", 2)]);
        MainWindow window = Open(Mixed(language));
        Play(("mic", 0.3f), ("process 1", 0.6f), ("process 2", 0.4f));
        Snapshot(window, $"mix-{language}");
        Assert.True(_model!.IsLive);
        Assert.True(_model.Level > 0.5);
        Assert.Equal([true, true, false, true], _model.Sources.Select(source => source.IsLive));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    public void Explains_the_missing_driver(string language)
    {
        _backend.Devices.RemoveAll(device => device.IsVirtualCable);
        MainWindow window = Open(RillSettings.Initial with { Language = language });
        Assert.True(_model!.NeedsSetup);
        Snapshot(window, $"setup-{language}");
        _model.OpenDownloadPageCommand.Execute(null);
        Assert.Equal(["https://vb-audio.com/Cable/"], _desktop.Opened);

        _backend.Devices.AddRange([FakeBackend.CableIn, FakeBackend.CableOut]);
        _backend.RaiseDevicesChanged();
        Step();
        Assert.True(_model.ShowsMixer);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    public void Shows_problems(string language)
    {
        _backend.Devices.Clear();
        _backend.Devices.AddRange([
            FakeBackend.Speakers with { IsDefault = false }, FakeBackend.CableIn with { IsDefault = true },
            FakeBackend.CableOut with { IsDefault = true }, FakeBackend.Microphone with { IsDefault = false }]);
        _backend.Refuse["mic"] = AudioFault.AccessDenied;
        MainWindow window = Open(new RillSettings
        {
            Language = language,
            Monitor = new MonitorSettings { Enabled = true },
            Sources =
            [
                new SourceSettings { Kind = SourceKind.Input },
                new SourceSettings { Kind = SourceKind.Input, Target = "mic", Name = "Microphone (Realtek)" },
                new SourceSettings { Kind = SourceKind.App, Target = "spotify.exe", Name = "Spotify" },
                new SourceSettings { Kind = SourceKind.System },
            ],
        });
        Assert.All([0, 1, 3], i => Assert.True(_model!.Sources[i].NeedsAttention));
        Assert.True(_model!.NeedsFix);
        Assert.NotNull(_model.MonitorProblem);
        Snapshot(window, $"problems-{language}");
        _model.Sources[1].FixCommand.Execute(null);
        Assert.Equal(["ms-settings:privacy-microphone"], _desktop.Opened);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    public async Task Gives_windows_back_the_real_devices(string language)
    {
        // What a computer looks like right after VB-CABLE was installed.
        AudioDevice screen = FakeBackend.Speakers with { Id = "screen", Name = "DELL S2721QS (NVIDIA High Definition Audio)", IsDefault = false };
        _backend.Devices.Clear();
        _backend.Devices.AddRange([
            screen, FakeBackend.Speakers with { IsDefault = false }, FakeBackend.CableIn with { IsDefault = true },
            FakeBackend.CableOut with { IsDefault = true }, FakeBackend.Microphone with { IsDefault = false }]);
        MainWindow window = Open(RillSettings.Initial with { Language = language });
        Snapshot(window, $"fix-{language}");
        Assert.True(_model!.NeedsFix);
        Assert.Equal("speakers", _model.FixOutput!.Id);
        Assert.Equal("mic", _model.FixInput!.Id);
        Assert.Equal(SourceState.WouldLoop, _engine.Status.Sources.Values.Single().State);

        await _model.FixDefaultsCommand.ExecuteAsync(null);
        Step();
        Assert.False(_model.NeedsFix);
        Assert.True(_model.Sources[0].IsLive);
        Assert.Equal(["speakers", "mic"], _backend.Devices.Where(device => device.IsDefault).Select(device => device.Id));
        Snapshot(window, $"fixed-{language}");

        window.Close();
    }

    [AvaloniaFact]
    public async Task Says_so_when_windows_refuses_the_change()
    {
        _backend.Devices.Remove(FakeBackend.CableIn);
        _backend.Devices.Add(FakeBackend.CableIn with { IsDefault = true });
        _backend.Devices.Remove(FakeBackend.Speakers);
        _backend.Devices.Add(FakeBackend.Speakers with { IsDefault = false });
        _backend.RefuseDefaults = true;
        MainWindow window = Open(RillSettings.Initial);
        Assert.False(_model!.ShowsFixInput);
        await _model.FixDefaultsCommand.ExecuteAsync(null);
        Assert.True(_model.FixFailed);
        Assert.True(_model.NeedsFix);
        window.Close();
    }

    [AvaloniaFact]
    public void Does_not_ask_for_a_microphone_that_does_not_exist()
    {
        _backend.Devices.Remove(FakeBackend.Microphone);
        _backend.Devices.Remove(FakeBackend.CableOut);
        _backend.Devices.Add(FakeBackend.CableOut with { IsDefault = true });
        MainWindow window = Open(RillSettings.Initial with { Language = "en" });
        Assert.False(_model!.NeedsFix);
        Assert.Equal("No microphone found", _model.Sources[0].StatusText);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    public void Shows_the_settings_and_listening_in(string language)
    {
        MainWindow window = Open(Mixed(language) with { Monitor = new MonitorSettings { Enabled = true } });
        Step();
        Snapshot(window, $"monitor-{language}");
        Button settings = window.FindControl<Button>("SettingsButton")!;
        settings.Flyout!.ShowAt(settings);
        Dispatcher.UIThread.RunJobs();
        Snapshot(window, $"settings-{language}");
        _model!.OpenRepositoryCommand.Execute(null);
        Assert.Equal(["https://github.com/jo9900/Rill"], _desktop.Opened);
        settings.Flyout.Hide();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Adds_a_source_from_the_picker()
    {
        _backend.Apps.AddRange([new AudioApp("spotify.exe", "Spotify", true, null), new AudioApp("chrome.exe", "Google Chrome", false, null)]);
        MainWindow window = Open(new RillSettings { Language = "zh-Hans" });
        Snapshot(window, "empty");
        window.FindControl<Button>("AddButton")!.Flyout!.ShowAt(window.FindControl<Button>("AddButton")!);
        await _model!.Picker.RefreshAsync();
        Dispatcher.UIThread.RunJobs();
        Snapshot(window, "picker");

        _model.Picker.Search = "spot";
        PickerItem item = Assert.Single(Assert.Single(_model.Picker.Groups).Items);
        _model.Picker.AddCommand.Execute(item);
        Assert.Equal("Spotify", Assert.Single(_model.Sources).Name);
        Assert.True(Assert.Single(Assert.Single(_model.Picker.Groups).Items).IsAdded);

        _model.Sources[0].RemoveCommand.Execute(null);
        Assert.True(_model.HasNoSources);
        window.Close();
    }

    [AvaloniaFact]
    public void Remembers_changes()
    {
        MainWindow window = Open(RillSettings.Initial);
        _model!.Sources[0].Volume = 42;
        _model.ToggleMuteCommand.Execute(null);
        _model.MonitorEnabled = true;
        window.Close();
        _model.Dispose();
        RillSettings saved = _store.Load();
        Assert.Equal((42, true, true), (saved.Sources[0].Volume, saved.Muted, saved.Monitor.Enabled));
    }

    [Fact]
    public void Every_text_exists_in_both_languages()
    {
        var resources = new System.Resources.ResourceManager("Rill.App.Localization.Strings", typeof(App).Assembly);
        IEnumerable<string> Keys(string culture) => resources
            .GetResourceSet(System.Globalization.CultureInfo.GetCultureInfo(culture), true, false)!
            .Cast<System.Collections.DictionaryEntry>().Select(entry => (string)entry.Key).Order();
        Assert.Equal(Keys(""), Keys("zh-Hans"));
    }
}
