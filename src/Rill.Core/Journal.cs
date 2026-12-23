namespace Rill.Core;

/// <summary>
/// A small text file of things that went wrong, for looking into a problem
/// afterwards. It stays on this computer.
/// </summary>
public static class Journal
{
    private const long MaxBytes = 256 * 1024;

    private static readonly Lock Gate = new();

    private static string? _last;

    public static string Path { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rill", "log.txt");

    public static void Write(string message)
    {
        lock (Gate)
        {
            // A fault that repeats every second is written once.
            if (message == _last) return;
            _last = message;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                if (File.Exists(Path) && new FileInfo(Path).Length > MaxBytes) File.Delete(Path);
                File.AppendAllText(Path, $"{DateTimeOffset.Now:u} {message}{Environment.NewLine}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Nowhere left to report to.
            }
        }
    }
}
