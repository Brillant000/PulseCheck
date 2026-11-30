using System.Text.Json;
using System.Text.Json.Serialization;

namespace PulseCheck;

/// <summary>The user's choices from the Settings tab and the automatic check. Stored in a small local JSON file.</summary>
public sealed class AppSettings
{
    /// <summary>Open PulseCheck when Windows starts (an entry in Task Manager, Startup tab).</summary>
    public bool LaunchAtStartup { get; set; }

    /// <summary>Relaunch PulseCheck with administrator rights when it is opened by hand, for fuller results.</summary>
    public bool AlwaysAdmin { get; set; }

    /// <summary>Measure the connection speed during the diagnostic (downloads about 10 MB). On unless turned off in Settings.</summary>
    public bool IncludeSpeed { get; set; } = true;

    /// <summary>Diagnostic findings the user chose to ignore (a key per finding, see <see cref="Scanner.CheckKey"/>).</summary>
    public List<string> IgnoredChecks { get; set; } = new();

    /// <summary>"startup", "daily" or "weekly" when the automatic check is on; null when it is off.</summary>
    public string? AutoCheck { get; set; }

    /// <summary>First launch of a regular exe (UTC): the 30-day trial counts from here. The Store package uses the Store's own trial instead.</summary>
    public DateTime? TrialStartUtc { get; set; }

    /// <summary>The scheduled tasks of versions 1.5 and 1.6 were looked for once and migrated.</summary>
    public bool LegacyChecked { get; set; }

    [JsonIgnore]
    public AutoFreq? AutoFreq
    {
        get => AutoCheck switch { "startup" => PulseCheck.AutoFreq.Startup, "daily" => PulseCheck.AutoFreq.Daily, "weekly" => PulseCheck.AutoFreq.Weekly, _ => null };
        set => AutoCheck = value?.ToString().ToLowerInvariant();
    }

    public static string FilePath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseCheck", "settings.json");

    static AppSettings? current;
    public static AppSettings Current => current ??= Load();

    /// <summary>Forget the cached copy (tests change <see cref="FilePath"/>).</summary>
    public static void Reset() => current = null;

    static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* a damaged file is replaced by the defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        current = this;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { CrashLog.Write(e, "settings"); }
    }
}
