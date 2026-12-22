using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rill.Core.Settings;

/// <summary>Reads and writes the settings file. Never leaves a half-written file behind.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rill", "settings.json");

    public RillSettings Load()
    {
        try
        {
            if (!File.Exists(path)) return RillSettings.Initial;
            RillSettings? settings = JsonSerializer.Deserialize<RillSettings>(File.ReadAllText(path), Options);
            return (settings ?? RillSettings.Initial).Normalized();
        }
        catch (JsonException)
        {
            // Keep the unreadable file so that nothing is lost for good.
            File.Move(path, path + ".bad", overwrite: true);
            return RillSettings.Initial;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return RillSettings.Initial;
        }
    }

    public void Save(RillSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
