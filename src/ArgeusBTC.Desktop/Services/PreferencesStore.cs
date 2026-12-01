using System.IO;
using System.Text.Json;

namespace ArgeusBTC.Desktop.Services;

/// <summary>Small user preferences (%LOCALAPPDATA%\ArgeusBTC\preferences.json).</summary>
public static class PreferencesStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArgeusBTC", "preferences.json");

    public sealed record Preferences(bool CountEnergyCost = true);

    public static Preferences Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public static void Save(Preferences prefs)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(prefs));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not fatal: the preference stays in memory for this run.
        }
    }
}
