using Rill.Core.Settings;

namespace Rill.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rill").FullName;

    private string SettingsPath => Path.Combine(_folder, "nested", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Starts_with_the_default_microphone()
    {
        SourceSettings source = Assert.Single(new SettingsStore(SettingsPath).Load().Sources);
        Assert.Equal(SourceKind.Input, source.Kind);
        Assert.Null(source.Target);
    }

    [Fact]
    public void Survives_a_round_trip()
    {
        var store = new SettingsStore(SettingsPath);
        var settings = new RillSettings
        {
            Sources = [new SourceSettings { Kind = SourceKind.App, Target = "chrome.exe", Name = "Chrome", Volume = 70, Muted = true }],
            Volume = 120,
            Monitor = new MonitorSettings { Enabled = true, DeviceId = "id", Volume = 50 },
            Language = "en",
        };
        store.Save(settings);
        RillSettings loaded = store.Load();
        Assert.Equal(settings.Sources, loaded.Sources);
        Assert.Equal(settings with { Sources = loaded.Sources }, loaded);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!));
    }

    [Fact]
    public void Keeps_a_damaged_file_aside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{ not json");
        Assert.Equal(RillSettings.Initial, new SettingsStore(SettingsPath).Load());
        Assert.True(File.Exists(SettingsPath + ".bad"));
    }

    [Fact]
    public void Repairs_values_out_of_range()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """
            { "volume": 900, "monitor": null,
              "sources": [ null, { "kind": "app", "name": "No target" }, { "kind": "system", "name": null, "volume": -4 } ] }
            """);
        RillSettings loaded = new SettingsStore(SettingsPath).Load();
        Assert.Equal(Loudness.Max, loaded.Volume);
        Assert.False(loaded.Monitor.Enabled);
        SourceSettings source = Assert.Single(loaded.Sources);
        Assert.Equal((0, ""), (source.Volume, source.Name));
    }
}
