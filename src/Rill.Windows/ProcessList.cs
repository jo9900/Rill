using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Rill.Windows.Interop;

namespace Rill.Windows;

internal readonly record struct ProcessInfo(int Id, int ParentId, string Executable);

internal static unsafe class ProcessList
{
    public static List<ProcessInfo> Snapshot()
    {
        var processes = new List<ProcessInfo>();
        nint snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.SnapshotProcesses, 0);
        if (snapshot is 0 or -1) return processes;
        try
        {
            NativeMethods.ProcessEntry entry = default;
            entry.Size = (uint)sizeof(NativeMethods.ProcessEntry);
            for (int more = NativeMethods.Process32FirstW(snapshot, &entry);
                 more != 0;
                 more = NativeMethods.Process32NextW(snapshot, &entry))
            {
                processes.Add(new ProcessInfo(
                    (int)entry.ProcessId, (int)entry.ParentProcessId, new string(entry.ExecutableFile)));
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(snapshot);
        }
        return processes;
    }

    /// <summary>Processes of the wanted apps whose parent is not the same app.</summary>
    public static ILookup<string, int> Roots(IEnumerable<ProcessInfo> processes, IReadOnlySet<string> executables)
    {
        ProcessInfo[] wanted = [.. processes.Where(process => executables.Contains(process.Executable))];
        Dictionary<int, string> names = wanted.ToDictionary(process => process.Id, process => process.Executable);
        return wanted
            .Where(process => !(names.TryGetValue(process.ParentId, out string? parent)
                && parent.Equals(process.Executable, StringComparison.OrdinalIgnoreCase)))
            .ToLookup(process => process.Executable, process => process.Id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Processes that own a window the user can see.</summary>
    public static HashSet<int> WithWindows()
    {
        var owners = new HashSet<int>();
        GCHandle handle = GCHandle.Alloc(owners);
        try
        {
            _ = NativeMethods.EnumWindows(&CollectOwner, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
        return owners;
    }

    public static string? PathOf(int processId)
    {
        nint process = NativeMethods.OpenProcess(NativeMethods.QueryLimitedInformation, 0, (uint)processId);
        if (process == 0) return null;
        const int capacity = 1024;
        char* buffer = stackalloc char[capacity];
        uint length = capacity;
        int found = NativeMethods.QueryFullProcessImageNameW(process, 0, buffer, ref length);
        _ = NativeMethods.CloseHandle(process);
        return found == 0 ? null : new string(buffer, 0, (int)length);
    }

    public static string DisplayName(string path)
    {
        string fallback = Path.GetFileNameWithoutExtension(path);
        try
        {
            string? description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            return string.IsNullOrEmpty(description) ? fallback : description;
        }
        catch (IOException)
        {
            return fallback;
        }
    }

    public static byte[]? IconPng(string path)
    {
        try
        {
            using Icon? icon = Icon.ExtractIcon(path, 0, 48);
            if (icon is null) return null;
            using Bitmap bitmap = icon.ToBitmap();
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or ExternalException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [UnmanagedCallersOnly]
    private static int CollectOwner(nint window, nint parameter)
    {
        bool visible = NativeMethods.IsWindowVisible(window) != 0
            && NativeMethods.GetWindowTextLengthW(window) > 0
            && ((long)NativeMethods.GetWindowLongPtrW(window, NativeMethods.ExtendedStyle) & NativeMethods.ToolWindow) == 0
            && !(NativeMethods.DwmGetWindowAttribute(window, NativeMethods.Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0);
        if (visible)
        {
            _ = NativeMethods.GetWindowThreadProcessId(window, out uint processId);
            ((HashSet<int>)GCHandle.FromIntPtr(parameter).Target!).Add((int)processId);
        }
        return 1;
    }
}
