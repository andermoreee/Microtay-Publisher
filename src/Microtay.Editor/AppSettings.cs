using System.Text.Json;

namespace Microtay.Editor;

/// <summary>
/// Where the program keeps its own data, and the data itself (recent files).
/// Installed: %APPDATA%\Microtay (settings) and %LOCALAPPDATA%\Microtay\AutoRecover.
/// Portable: a file named <c>portable.txt</c> beside the .exe puts everything in a <c>Data</c> folder beside it,
/// so the program leaves nothing on the computer it runs on.
/// </summary>
public sealed class AppSettings
{
    public const string PortableMarker = "portable.txt";
    public const int MaxRecent = 20;

    public string SettingsDirectory { get; }
    public string RecoveryDirectory { get; }
    public bool Portable { get; }
    /// <summary>Set when the settings file could not be read or written; the program goes on with defaults.</summary>
    public string? LastError { get; private set; }

    AppSettings(string settingsDir, string recoveryDir, bool portable)
    {
        SettingsDirectory = settingsDir;
        RecoveryDirectory = recoveryDir;
        Portable = portable;
    }

    /// <summary>Chooses the folders for a program whose .exe is in <paramref name="exeDirectory"/>.</summary>
    public static AppSettings For(string exeDirectory)
    {
        if (File.Exists(Path.Combine(exeDirectory, PortableMarker)))
        {
            var data = Path.Combine(exeDirectory, "Data");
            return new AppSettings(data, Path.Combine(data, "AutoRecover"), portable: true);
        }
        var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Microtay");
        return new AppSettings(roaming, AutoRecovery.DefaultDirectory, portable: false);
    }

    /// <summary>For tests: explicit folders.</summary>
    public static AppSettings At(string settingsDir, string recoveryDir) => new(settingsDir, recoveryDir, portable: false);

    string RecentPath => Path.Combine(SettingsDirectory, "recent.json");

    /// <summary>The saved recent-files list, newest first. A missing or damaged file gives an empty list.</summary>
    public List<string> LoadRecent()
    {
        try
        {
            if (!File.Exists(RecentPath)) return [];
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentPath)) ?? [];
            return list.Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p))
                       .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = e.Message;
            return [];
        }
    }

    /// <summary>Saves the list (written to a temporary file, then moved, so a crash never leaves half a file).</summary>
    public bool SaveRecent(IEnumerable<string> recent)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var tmp = RecentPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(recent.Take(MaxRecent).ToList()));
            File.Move(tmp, RecentPath, overwrite: true);
            LastError = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = e.Message;
            return false;
        }
    }
}
