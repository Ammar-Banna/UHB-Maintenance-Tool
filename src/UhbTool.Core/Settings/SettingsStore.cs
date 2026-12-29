using System.Text.Json;

namespace UhbTool.Core;

public sealed record Settings
{
    public string Language { get; init; } = "ar";

    /// <summary>Who is using the tool, for the reports and the device log.</summary>
    public string Technician { get; init; } = "";

    public string? PasswordHash { get; init; }
}

public sealed class SettingsStore(string path)
{
    /// <summary>True when the file exists but cannot be read; it must not be mistaken for a first run.</summary>
    public bool Unreadable { get; private set; }

    public Settings Load()
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json.Options) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Unreadable = true;
            return new();
        }
    }

    public void Save(Settings settings) => Json.WriteAtomic(path, JsonSerializer.Serialize(settings, Json.Options));
}
