using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using Rill.Core;

namespace Rill.Windows;

public sealed class WindowsDesktop : IDesktop
{
    public const string BackgroundArgument = "--background";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Rill";

    public bool StartsAtLogin
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
            {
                key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" {BackgroundArgument}");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
    }

    public void Open(string uri)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // No browser or settings page to open; there is nothing else to try.
        }
    }
}
