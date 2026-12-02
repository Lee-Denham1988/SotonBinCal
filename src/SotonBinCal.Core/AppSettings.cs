using System.Text.Json;
using System.Text.Json.Serialization;

namespace SotonBinCal.Core;

public sealed class AppSettings
{
    /// <summary>Unique Property Reference Number used by the council calendar.</summary>
    public string? Uprn { get; set; }
    public string? AddressLabel { get; set; }
    public string? Postcode { get; set; }

    public ReminderOptions Reminders { get; set; } = new();
    public int RefreshIntervalHours { get; set; } = 12;
    public bool StartWithWindows { get; set; } = true;
}

public sealed class CachedCalendar
{
    public string? Uprn { get; set; }
    public DateTime FetchedUtc { get; set; }
    public string Ics { get; set; } = "";
}

/// <summary>JSON persistence under %LOCALAPPDATA%\SotonBinCal.</summary>
public sealed class AppStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public AppStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SotonBinCal");
        Directory.CreateDirectory(Folder);
    }

    public string Folder { get; }
    private string SettingsPath => Path.Combine(Folder, "settings.json");
    private string StatePath => Path.Combine(Folder, "reminder-state.json");
    private string CachePath => Path.Combine(Folder, "calendar.json");

    public AppSettings LoadSettings() => Load<AppSettings>(SettingsPath) ?? new AppSettings();
    public void SaveSettings(AppSettings s) => Save(SettingsPath, s);

    public ReminderState LoadState() => Load<ReminderState>(StatePath) ?? new ReminderState();
    public void SaveState(ReminderState s) => Save(StatePath, s);

    public CachedCalendar? LoadCache() => Load<CachedCalendar>(CachePath);
    public void SaveCache(CachedCalendar c) => Save(CachePath, c);

    private static T? Load<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null; // corrupt file → defaults
        }
    }

    private static void Save<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
        File.Move(tmp, path, overwrite: true);
    }
}
