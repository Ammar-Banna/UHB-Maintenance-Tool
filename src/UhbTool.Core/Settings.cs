using System.Security.Cryptography;
using System.Text.Json;

namespace UhbTool.Core;

public static class PasswordHash
{
    public const int MinimumLength = 8;
    private const int Iterations = 600_000;

    public static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(Derive(password, salt, Iterations))}";
    }

    public static bool Verify(string password, string stored)
    {
        try
        {
            var parts = stored.Split('.');
            return parts.Length == 3 && CryptographicOperations.FixedTimeEquals(
                Derive(password, Convert.FromBase64String(parts[1]), int.Parse(parts[0])), Convert.FromBase64String(parts[2]));
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
}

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
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json.Options) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Unreadable = true;
            return new();
        }
    }

    public void Save(Settings settings) => Json.WriteAtomic(path, JsonSerializer.Serialize(settings, Json.Options));
}
