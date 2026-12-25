using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UhbTool.Core;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Writes through a temporary file, so pulling the USB out mid-save cannot leave half a file.</summary>
    public static void WriteAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class CatalogStore(string path)
{
    private string BackupPath => path + ".bak";

    /// <summary>Set when <see cref="Load"/> could not use the main file.</summary>
    public Msg? LoadWarning { get; private set; }

    public static Catalog Default()
    {
        using var stream = typeof(CatalogStore).Assembly.GetManifestResourceStream("default-catalog.json")!;
        return JsonSerializer.Deserialize<Catalog>(stream, Json.Options)!;
    }

    public Catalog Load()
    {
        LoadWarning = null;
        if (!File.Exists(path)) return TryRead(BackupPath) ?? Default();
        if (TryRead(path) is { } catalog) return catalog;

        // Keep the damaged file so nothing the owner wrote is lost.
        try { File.Copy(path, path + ".damaged", overwrite: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (TryRead(BackupPath) is { } backup)
        {
            LoadWarning = new("catalog.usedBackup");
            return backup;
        }
        LoadWarning = new("catalog.usedDefault");
        return Default();
    }

    public void Save(Catalog catalog)
    {
        if (catalog.Validate() is { } problem) throw new InvalidDataException(problem.In("en"));
        if (TryRead(path) is not null) File.Copy(path, BackupPath, overwrite: true);
        Json.WriteAtomic(path, JsonSerializer.Serialize(catalog, Json.Options));
    }

    private static Catalog? TryRead(string file)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(file), Json.Options);
            return catalog is not null && catalog.Validate() is null ? catalog : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NullReferenceException)
        {
            return null;
        }
    }
}
