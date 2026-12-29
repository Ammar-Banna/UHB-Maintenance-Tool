using System.Text.Json;

namespace UhbTool.Core;

/// <summary>Reads and saves the catalogue, with a backup for when the file is damaged.</summary>
public sealed class CatalogStore(string path)
{
    private string BackupPath => path + ".bak";
    private string DamagedPath => path + ".damaged";

    /// <summary>Set when <see cref="Load"/> could not use the main file, until a person saves a new one.</summary>
    public Msg? LoadWarning { get; private set; }

    /// <summary>The samples that come with the tool.</summary>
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

        KeepDamagedFile();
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
        LoadWarning = null;
    }

    /// <summary>Nothing the owner wrote may be lost.</summary>
    private void KeepDamagedFile()
    {
        try { File.Copy(path, DamagedPath, overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static Catalog? TryRead(string file)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<Catalog>(File.ReadAllText(file), Json.Options);
            return catalog is not null && catalog.Validate() is null ? catalog : null;
        }
        // The last two come from nulls inside lists, which the reader lets through.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NullReferenceException or ArgumentException)
        {
            return null;
        }
    }
}
