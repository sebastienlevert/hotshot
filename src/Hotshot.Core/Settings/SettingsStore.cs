using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hotshot.Core.Hotkeys;

namespace Hotshot.Core.Settings;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>Loads and atomically saves <see cref="AppSettings"/>.</summary>
public sealed class SettingsStore
{
    private readonly string _path;
    private readonly string? _defaultSaveFolder;
    private readonly Lock _gate = new();

    public SettingsStore(string path, string? defaultSaveFolder = null)
    {
        if (defaultSaveFolder is not null && !Path.IsPathFullyQualified(defaultSaveFolder))
            throw new ArgumentException("The default captures folder must be an absolute path.", nameof(defaultSaveFolder));
        _path = path;
        _defaultSaveFolder = defaultSaveFolder;
    }

    public event EventHandler<AppSettings>? Saved;

    public string FilePath => _path;

    public static string Serialize(AppSettings settings) =>
        JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings);

    public static AppSettings Deserialize(string json) =>
        (JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings) ?? new AppSettings()).Normalize();

    /// <summary>Loads settings; a corrupt file is backed up and defaults are returned.</summary>
    /// <exception cref="IOException">Existing settings could not be read or preserved.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to existing settings or their backup was denied.</exception>
    public AppSettings Load()
    {
        lock (_gate)
        {
            try
            {
                var json = File.ReadAllText(_path);
                var settings = Deserialize(json);
                if (CanonicalizeShortcutAliases(settings))
                {
                    var backup = _path + ".shortcut-alias-" + Guid.NewGuid().ToString("N");
                    File.Copy(_path, backup);
                    Save(settings, validate: false);
                }
                return settings;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return CreateDefaults();
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                File.Copy(_path, _path + ".corrupt", overwrite: true);
                return CreateDefaults();
            }
        }
    }

    private AppSettings CreateDefaults()
    {
        var settings = new AppSettings();
        if (_defaultSaveFolder is not null) settings.General.SaveFolder = _defaultSaveFolder;
        return settings.Normalize();
    }

    public AppSettings Save(AppSettings settings) => Save(settings, validate: true);

    private AppSettings Save(AppSettings settings, bool validate)
    {
        var candidate = settings.Clone();
        CanonicalizeShortcutAliases(candidate);
        lock (_gate)
        {
            if (validate)
            {
                var errors = candidate.Validate();
                if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Serialize(candidate.Normalize()));
                File.Move(temp, _path, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        Saved?.Invoke(this, candidate);
        return candidate;
    }

    private static bool CanonicalizeShortcutAliases(AppSettings settings)
    {
        var changed = false;
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var value = settings.Hotkeys.Get(action);
            var key = value?.Split('+').LastOrDefault()?.Trim();
            if (key is null || !key.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(key.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) ||
                !KeyNames.IsPrintScreen(code) || code == KeyNames.PrintScreen)
                continue;
            if (Hotkey.TryParse(value, out var hotkey))
            {
                settings.Hotkeys.Set(action, hotkey.ToString());
                changed = true;
            }
        }
        return changed;
    }
}
