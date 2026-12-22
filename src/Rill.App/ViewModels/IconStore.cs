using Avalonia.Media.Imaging;

namespace Rill.App.ViewModels;

/// <summary>Remembers the icons of added apps, so a card keeps its icon while the app is closed.</summary>
public sealed class IconStore(string folder)
{
    public static Bitmap? Decode(byte[]? png)
    {
        if (png is null) return null;
        try
        {
            using var stream = new MemoryStream(png);
            return new Bitmap(stream);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    public Bitmap? Load(string executable)
    {
        try
        {
            string path = PathFor(executable);
            return File.Exists(path) ? Decode(File.ReadAllBytes(path)) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Save(string executable, byte[] png)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(PathFor(executable), png);
        }
        catch (IOException)
        {
            // An icon is decoration; the card falls back to a symbol.
        }
    }

    // The name comes from the settings file, so keep it inside the folder.
    private string PathFor(string executable) => Path.Combine(folder, Path.GetFileName(executable) + ".png");
}
