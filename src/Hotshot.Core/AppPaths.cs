namespace Hotshot.Core;

/// <summary>Well-known locations for Hotshot's user data.</summary>
public sealed class AppPaths
{
    private readonly string? _legacyDataDirectory;

    public AppPaths(string dataDirectory, string? legacyDataDirectory = null)
    {
        DataDirectory = dataDirectory;
        _legacyDataDirectory = legacyDataDirectory;
    }

    /// <summary>Default: %USERPROFILE%\.hotshot. %LocalAppData%\Hotshot is owned by the installer.</summary>
    public static AppPaths Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".hotshot"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hotshot"));

    public string DataDirectory { get; }
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public string HistoryFile => Path.Combine(DataDirectory, "history.json");
    public string ThumbnailsDirectory => Path.Combine(DataDirectory, "thumbnails");
    public string OriginalsDirectory => Path.Combine(DataDirectory, "originals");
    public string LogFile => Path.Combine(DataDirectory, "hotshot.log");
    public static string TempDirectory => Path.Combine(Path.GetTempPath(), "Hotshot");

    public static string DefaultSaveFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Hotshot");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ThumbnailsDirectory);
        Directory.CreateDirectory(OriginalsDirectory);
        MigrateLegacyData();
    }

    private void MigrateLegacyData()
    {
        if (_legacyDataDirectory is null || !Directory.Exists(_legacyDataDirectory) ||
            string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_legacyDataDirectory)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(DataDirectory)), StringComparison.OrdinalIgnoreCase))
            return;
        var marker = Path.Combine(DataDirectory, ".legacy-migration-complete");
        if (File.Exists(marker)) return;

        foreach (var file in Directory.EnumerateFiles(_legacyDataDirectory))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("settings.json.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("history.json", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("pending-recording.json", StringComparison.OrdinalIgnoreCase))
                CopyLegacyFile(file, Path.Combine(DataDirectory, name));
        }

        foreach (var name in new[] { "thumbnails", "originals", "components" })
        {
            var source = Path.Combine(_legacyDataDirectory, name);
            if (Directory.Exists(source) && (File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0)
            {
                var destination = Path.Combine(DataDirectory, name);
                CopyLegacyDirectory(source, destination);
            }
        }

        File.WriteAllText(marker, string.Empty);
    }

    private static void CopyLegacyDirectory(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source))
            CopyLegacyFile(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                CopyLegacyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private static void CopyLegacyFile(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0 || File.Exists(destination)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try { File.Copy(source, destination); }
        catch (IOException) when (File.Exists(destination)) { }
    }
}
