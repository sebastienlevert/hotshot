using Hotshot.Core.Hotkeys;
using Hotshot.Core.Settings;

namespace Hotshot.Core.Tests;

public sealed class LocalSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "hotshot-local-settings-" + Guid.NewGuid().ToString("N"));

    public LocalSettingsTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void DefaultConfigurationUsesTheUserProfile()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(Path.Combine(profile, ".hotshot"), AppPaths.Default.DataDirectory);
        Assert.Equal(Path.Combine(profile, ".hotshot", "settings.json"), AppPaths.Default.SettingsFile);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Hotshot"), AppPaths.DefaultSaveFolder);
    }

    [Fact]
    public void LegacySettingsAndUserDataAreCopiedWithoutOverwritingTheDestination()
    {
        var legacy = Path.Combine(_directory, "legacy");
        var local = Path.Combine(_directory, "local");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(local);
        var old = new AppSettings();
        old.General.Theme = AppTheme.Dark;
        old.General.SaveFolder = Path.Combine(_directory, "chosen-captures");
        new SettingsStore(Path.Combine(legacy, "settings.json")).Save(old);
        File.WriteAllText(Path.Combine(legacy, "history.json"), "history");
        File.WriteAllText(Path.Combine(legacy, "history.json.journal"), "journal");
        File.WriteAllText(Path.Combine(legacy, "pending-recording.json"), "recording");
        Directory.CreateDirectory(Path.Combine(legacy, "originals"));
        File.WriteAllText(Path.Combine(legacy, "originals", "image.png"), "private");
        Directory.CreateDirectory(Path.Combine(legacy, "thumbnails"));
        File.WriteAllText(Path.Combine(legacy, "thumbnails", "image.png"), "thumbnail");

        var paths = new AppPaths(local, legacy);
        paths.EnsureCreated();
        var restored = new SettingsStore(paths.SettingsFile).Load();
        Assert.Equal(AppTheme.Dark, restored.General.Theme);
        Assert.Equal(old.General.SaveFolder, restored.General.SaveFolder);
        Assert.Equal("history", File.ReadAllText(paths.HistoryFile));
        Assert.Equal("journal", File.ReadAllText(paths.HistoryFile + ".journal"));
        Assert.Equal("recording", File.ReadAllText(Path.Combine(local, "pending-recording.json")));
        Assert.Equal("private", File.ReadAllText(Path.Combine(paths.OriginalsDirectory, "image.png")));
        Assert.Equal("thumbnail", File.ReadAllText(Path.Combine(paths.ThumbnailsDirectory, "image.png")));
        Assert.True(File.Exists(Path.Combine(legacy, "settings.json")));

        restored.General.Theme = AppTheme.Light;
        new SettingsStore(paths.SettingsFile).Save(restored);
        File.WriteAllText(Path.Combine(legacy, "history.json"), "older");
        paths.EnsureCreated();
        Assert.Equal(AppTheme.Light, new SettingsStore(paths.SettingsFile).Load().General.Theme);
        Assert.Equal("history", File.ReadAllText(paths.HistoryFile));
    }

    [Fact]
    public void ExistingDestinationWinsEvenWhenLegacyMigrationIsNotComplete()
    {
        var legacy = Path.Combine(_directory, "legacy");
        var local = Path.Combine(_directory, "local");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(local);
        var old = new AppSettings { General = new() { Theme = AppTheme.Dark } };
        var current = new AppSettings { General = new() { Theme = AppTheme.Light } };
        new SettingsStore(Path.Combine(legacy, "settings.json")).Save(old);
        new SettingsStore(Path.Combine(local, "settings.json")).Save(current);
        File.WriteAllText(Path.Combine(legacy, "history.json"), "history");
        var paths = new AppPaths(local, legacy);
        paths.EnsureCreated();
        Assert.Equal(AppTheme.Light, new SettingsStore(paths.SettingsFile).Load().General.Theme);
        Assert.Equal("history", File.ReadAllText(paths.HistoryFile));
    }

    [Fact]
    public void LegacyCloudSettingsAreNotImportedAndSeparateProfilesNeverShare()
    {
        var legacy = Path.Combine(_directory, "legacy");
        var local = Path.Combine(_directory, "local");
        Directory.CreateDirectory(Path.Combine(legacy, "Apps", "Hotshot"));
        File.WriteAllText(Path.Combine(legacy, "Apps", "Hotshot", "settings.json"), "cloud");
        File.WriteAllText(Path.Combine(legacy, "settings-sync.json"), "cloud configuration");
        var paths = new AppPaths(local, legacy);
        paths.EnsureCreated();
        Assert.False(File.Exists(paths.SettingsFile));
        Assert.False(File.Exists(Path.Combine(local, "settings-sync.json")));
        var first = new SettingsStore(paths.SettingsFile);
        var settings = first.Load();
        settings.General.Theme = AppTheme.Dark;
        first.Save(settings);
        var second = new SettingsStore(Path.Combine(_directory, "another", "settings.json"));
        Assert.Equal(AppTheme.System, second.Load().General.Theme);
        Assert.Equal("cloud", File.ReadAllText(Path.Combine(legacy, "Apps", "Hotshot", "settings.json")));
    }

    [Fact]
    public void RemoteLegacyShortcutIsCanonicalizedAndOriginalIsPreserved()
    {
        var path = Path.Combine(_directory, "settings.json");
        var settings = new AppSettings();
        settings.Hotkeys.RegionScreenshot = "Ctrl+0x40";
        settings.Hotkeys.MonitorScreenshot = "Ctrl+F9";
        var raw = SettingsStore.Serialize(settings);
        File.WriteAllText(path, raw);
        var store = new SettingsStore(path);
        var recovered = store.Load();
        Assert.Equal("Ctrl+PrintScreen", recovered.Hotkeys.RegionScreenshot);
        Assert.Equal("Ctrl+F9", recovered.Hotkeys.MonitorScreenshot);
        var backup = Assert.Single(Directory.GetFiles(_directory, "settings.json.shortcut-alias-*"));
        Assert.Equal(raw, File.ReadAllText(backup));
        Assert.Equal("Ctrl+PrintScreen", new SettingsStore(path).Load().Hotkeys.RegionScreenshot);
        Assert.True(Hotkey.TryParse("Ctrl+0x40", out var alias));
        Assert.Equal(KeyNames.PrintScreen, alias.Key);
        Assert.True(Hotkey.TryParse("Ctrl+F9", out _));
    }
}
