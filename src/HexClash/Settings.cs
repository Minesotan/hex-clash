using System.Text.Json;

namespace HexClash;

/// <summary>User preferences, stored as JSON in %AppData%/HexClash.</summary>
public sealed class Settings
{
    public bool Fullscreen { get; set; }
    public bool Sound { get; set; } = true;
    public float Volume { get; set; } = 0.7f;
    public int Difficulty { get; set; } = 2;      // 1 easy, 2 medium, 3 hard
    public bool PlayFirst { get; set; } = true;   // vs computer
    public string LastAddress { get; set; } = "";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HexClash", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch
        {
            // Corrupt or unreadable settings: fall back to defaults.
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Not fatal.
        }
    }
}
