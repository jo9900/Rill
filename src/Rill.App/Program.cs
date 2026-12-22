using System.Runtime;
using Avalonia;
using Rill.Core;

namespace Rill.App;

internal static class Program
{
    private const string InstanceName = @"Local\Rill.Instance";

    [STAThread]
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Rill runs on Windows 11.");
            return 1;
        }

        // The first instance waits on this event; a second one signals it and leaves.
        using var instance = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out bool isFirst);
        if (!isFirst)
        {
            instance.Set();
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Journal.Write(e.ExceptionObject.ToString() ?? "Unknown failure");

        // Garbage collection pauses would be heard as gaps.
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        RegisteredWaitHandle listener = ThreadPool.RegisterWaitForSingleObject(
            instance, (_, _) => (Application.Current as App)?.RequestWindow(), null, Timeout.Infinite, executeOnlyOnce: false);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            listener.Unregister(null);
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
