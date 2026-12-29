using System.Text.Json.Serialization;

namespace UhbTool.Core;

/// <summary>A task in the list: a program to install, or something the tool does itself.</summary>
public sealed record ProgramDef
{
    public const int MinTimeout = 1, MaxTimeout = 600;

    private static readonly string[] PerUserPlaces = ["appx:", "%AppData%", "%LocalAppData%", "%UserProfile%"];

    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string NameAr { get; init; } = "";

    /// <summary>Name of a built-in action. When set, <see cref="Steps"/> is not used.</summary>
    public string? Action { get; init; }

    public List<InstallStep> Steps { get; init; } = [];

    /// <summary>
    /// Proof that the program is installed; any one is enough. Normally a path, where "*" stands for part of a name.
    /// "appx:Name" checks a Store app, and "app:Name" the name in Windows' list of programs.
    /// </summary>
    public List<string> Verify { get; init; } = [];

    /// <summary>The technician must complete something on screen.</summary>
    public bool Interactive { get; init; }

    /// <summary>Never included in "select all".</summary>
    public bool Sensitive { get; init; }

    public int TimeoutMinutes { get; init; } = 60;

    /// <summary>Affects only the account that runs the tool, not everyone on the device.</summary>
    [JsonIgnore]
    public bool PerUser =>
        Action is "system-settings" or "desktop"
        || Verify.Any(path => PerUserPlaces.Any(place => path.StartsWith(place, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The file can be edited by hand, so any number may be in it.</summary>
    [JsonIgnore]
    public TimeSpan TimeLimit => TimeSpan.FromMinutes(Math.Clamp(TimeoutMinutes, MinTimeout, MaxTimeout));

    public string DisplayName(string language) => Text.PickName(Name, NameAr, language);
}
