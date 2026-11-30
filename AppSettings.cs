using System.Text.Json;

namespace GameThermal80;

internal sealed record AppSettings(bool AllLoads = false, string[]? Games = null,
    bool LaunchWithWindows = false, bool AutoEnable = false, bool RunElevated = false,
    bool WriteCsv = true, bool AutoAddGames = false)
{
    public static AppSettings Load(string path) => File.Exists(path)
        ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new()
        : new();

    public void Save(string path)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this));
        File.Move(temporary, path, overwrite: true);
    }
}
