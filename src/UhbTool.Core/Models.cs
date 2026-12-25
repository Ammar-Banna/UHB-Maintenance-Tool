using System.Text.Json.Serialization;

namespace UhbTool.Core;

/// <summary>One installer to run. A program may need several, e.g. an English and an Arabic package.</summary>
public sealed record InstallStep
{
    /// <summary>File inside the setupFiles folder. "*" stands for the version; the highest one is used.</summary>
    public string File { get; init; } = "";
    public string Arguments { get; init; } = "";
    /// <summary>An optional step is skipped when its file is missing.</summary>
    public bool Optional { get; init; }
    /// <summary>For .zip files: the folder to extract into.</summary>
    public string? ExtractTo { get; init; }
    /// <summary>For .zip files: the program to place a desktop shortcut for.</summary>
    public string? Shortcut { get; init; }
    /// <summary>Install from winget instead of a file.</summary>
    public string? WingetId { get; init; }
}

public sealed record ProgramDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string NameAr { get; init; } = "";
    /// <summary>Name of a built-in action. When set, <see cref="Steps"/> is not used.</summary>
    public string? Action { get; init; }
    public List<InstallStep> Steps { get; init; } = [];
    /// <summary>Paths that prove the program is installed; any one is enough. "*" stands for part of a name, "appx:Name" checks a Store app, "app:Name" the name in Windows' list of programs.</summary>
    public List<string> Verify { get; init; } = [];
    /// <summary>The technician must complete something on screen.</summary>
    public bool Interactive { get; init; }
    /// <summary>Never included in "select all".</summary>
    public bool Sensitive { get; init; }
    public int TimeoutMinutes { get; init; } = 60;

    /// <summary>Affects only the account that runs the tool, not everyone on the device.</summary>
    [JsonIgnore]
    public bool PerUser => Action is "system-settings" or "desktop"
        || Verify.Any(v => new[] { "appx:", "%AppData%", "%LocalAppData%", "%UserProfile%" }.Any(p => v.StartsWith(p, StringComparison.OrdinalIgnoreCase)));

    public string DisplayName(string language) => language == "ar" && NameAr != "" ? NameAr : Name;
}

public sealed record GroupDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string NameAr { get; init; } = "";
    public List<string> Programs { get; init; } = [];

    public string DisplayName(string language) => language == "ar" && NameAr != "" ? NameAr : Name;
}

public sealed record Catalog
{
    public List<ProgramDef> Programs { get; init; } = [];
    public List<GroupDef> Groups { get; init; } = [];

    public IEnumerable<ProgramDef> ProgramsOf(GroupDef group) =>
        group.Programs.Select(id => Programs.First(p => p.Id == id));

    /// <summary>Returns the first problem found, or null when the catalogue is sound.</summary>
    public Msg? Validate()
    {
        var ids = new HashSet<string>();
        foreach (var p in Programs)
        {
            if (string.IsNullOrWhiteSpace(p.Name)) return new("catalog.noName");
            if (!ids.Add(p.Id)) return new("catalog.duplicate", p.Name);
            if (p.Action is null && p.Steps.Count == 0) return new("catalog.noFile", p.Name);
            foreach (var s in p.Steps)
            {
                if (s.WingetId is not null) continue;
                if (string.IsNullOrWhiteSpace(s.File)) return new("catalog.noFile", p.Name);
                if (!CommandBuilder.IsSupported(s.File)) return new("catalog.badType", p.Name, s.File);
                if (CommandBuilder.IsZip(s.File) && string.IsNullOrWhiteSpace(s.ExtractTo)) return new("catalog.noExtract", p.Name);
            }
        }
        var groupIds = new HashSet<string>();
        foreach (var g in Groups)
        {
            if (string.IsNullOrWhiteSpace(g.Name)) return new("catalog.noName");
            if (!groupIds.Add(g.Id)) return new("catalog.duplicate", g.Name);
            if (g.Programs.FirstOrDefault(id => !ids.Contains(id)) is { } unknown) return new("catalog.unknown", g.Name, unknown);
        }
        return null;
    }
}
