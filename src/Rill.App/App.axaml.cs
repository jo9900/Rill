using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Rill.App.Localization;
using Rill.App.ViewModels;
using Rill.App.Views;
using Rill.Core.Engine;
using Rill.Core.Settings;
using Rill.Windows;

namespace Rill.App;

/// <summary>Owns the engine and the tray icon. The window comes and goes; the sound stays.</summary>
public sealed class App : Application
{
    private IAudioBackend? _backend;
    private MixEngine? _engine;
    private MainViewModel? _model;
    private MainWindow? _window;
    private TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (OperatingSystem.IsWindows() && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _backend = new WindowsAudioBackend();
            _engine = new MixEngine(_backend);
            var icons = new IconStore(Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "icons"));
            _model = new MainViewModel(_engine, _backend, new SettingsStore(SettingsStore.DefaultPath), icons, new WindowsDesktop());
            _model.LanguageChanged += OnLanguageChanged;
            _engine.Start();
            _tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Rill/Assets/rill.ico"))),
                ToolTipText = "Rill",
            };
            _tray.Clicked += (_, _) => ShowWindow();
            BuildTrayMenu();
            desktop.Exit += (_, _) => ShutDown();
            if (desktop.Args?.Contains(WindowsDesktop.BackgroundArgument) != true) ShowWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Any thread. Also called when Rill is started a second time.</summary>
    public void RequestWindow() => Dispatcher.UIThread.Post(ShowWindow);

    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow { DataContext = _model };
            _window.Closed += (_, _) => _window = null;
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void OnLanguageChanged()
    {
        // Views read their text once, so make new ones. Not from inside the
        // list that is reporting the choice, though.
        Dispatcher.UIThread.Post(() =>
        {
            BuildTrayMenu();
            RecreateModel();
            _window?.Close();
            ShowWindow();
        });
    }

    private void RecreateModel()
    {
        if (!OperatingSystem.IsWindows()) return;
        _model!.LanguageChanged -= OnLanguageChanged;
        _model.Dispose();
        var icons = new IconStore(Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "icons"));
        _model = new MainViewModel(_engine!, _backend!, new SettingsStore(SettingsStore.DefaultPath), icons, new WindowsDesktop());
        _model.LanguageChanged += OnLanguageChanged;
    }

    private void BuildTrayMenu()
    {
        var open = new NativeMenuItem(Text.Get("TrayOpen"));
        open.Click += (_, _) => ShowWindow();
        var mute = new NativeMenuItem(Text.Get("TrayMute")) { ToggleType = MenuItemToggleType.CheckBox, IsChecked = _model!.IsMuted };
        mute.Click += (_, _) => _model.ToggleMuteCommand.Execute(null);
        var quit = new NativeMenuItem(Text.Get("TrayQuit"));
        quit.Click += (_, _) => (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

        var menu = new NativeMenu { open, mute, new NativeMenuItemSeparator(), quit };
        menu.Opening += (_, _) => mute.IsChecked = _model.IsMuted;
        _tray!.Menu = menu;
    }

    private void ShutDown()
    {
        _tray?.Dispose();
        _model?.Dispose();
        _engine?.Dispose();
        _backend?.Dispose();
    }
}
