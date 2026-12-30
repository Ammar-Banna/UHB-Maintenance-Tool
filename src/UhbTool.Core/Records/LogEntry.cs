using System.Text.Json.Serialization;

namespace UhbTool.Core;

public sealed record LoggedTask(string Id, string Name, string NameAr, Outcome Outcome)
{
    // Not a constructor: a second one would stop the log from being read back.
    public static LoggedTask For(ProgramDef program, Outcome outcome) => new(program.Id, program.Name, program.NameAr, outcome);
}

/// <summary>One finished run on one device.</summary>
public sealed record LogEntry
{
    public string Device { get; init; } = "";
    public string Serial { get; init; } = "";
    public string Model { get; init; } = "";
    public string Group { get; init; } = "";
    public string GroupAr { get; init; } = "";
    public string Technician { get; init; } = "";
    public DateTime Finished { get; init; }
    public double Minutes { get; init; }
    public string Report { get; init; } = "";
    public List<LoggedTask> Tasks { get; init; } = [];

    /// <summary>The rest of the group: Skipped when already in place, NotRun when left out. Without sensitive tasks left out.</summary>
    public List<LoggedTask> Others { get; init; } = [];

    /// <summary>The device name can change or repeat, so it is used only when there is no serial number.</summary>
    [JsonIgnore]
    public string Key => (Serial != "" ? "serial:" + Serial : "name:" + Device).ToUpperInvariant();

    public int Count(Outcome outcome) => Tasks.Count(t => t.Outcome == outcome);
}
