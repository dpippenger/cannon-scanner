using System.Text.Json;

namespace Flatbed.App;

/// <summary>Choices remembered between runs.</summary>
public sealed class Settings
{
    public string? ScannerAddress { get; set; }
    public string? ScannerName { get; set; }
    public int Paper { get; set; }
    public int Resolution { get; set; } = 300;
    public bool Color { get; set; } = true;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "FlatbedScan", "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new Settings(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember a preference shouldn't interrupt scanning.
        }
    }
}
