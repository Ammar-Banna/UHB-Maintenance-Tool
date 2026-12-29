namespace UhbTool.Core;

/// <summary>Every program and group the tool knows.</summary>
public sealed record Catalog
{
    public List<ProgramDef> Programs { get; init; } = [];
    public List<GroupDef> Groups { get; init; } = [];

    public IEnumerable<ProgramDef> ProgramsOf(GroupDef group) =>
        group.Programs.Distinct().Select(id => Programs.First(p => p.Id == id));

    /// <summary>Returns the first problem found, or null when the catalogue is sound.</summary>
    public Msg? Validate()
    {
        var programIds = new HashSet<string>();
        foreach (var program in Programs)
        {
            if (string.IsNullOrWhiteSpace(program.Name)) return new("catalog.noName");
            if (!programIds.Add(program.Id)) return new("catalog.duplicate", program.Name);
            if (ProblemIn(program) is { } problem) return problem;
        }

        var groupIds = new HashSet<string>();
        foreach (var group in Groups)
        {
            if (string.IsNullOrWhiteSpace(group.Name)) return new("catalog.noName");
            if (!groupIds.Add(group.Id)) return new("catalog.duplicate", group.Name);
            foreach (var id in group.Programs)
                if (!programIds.Contains(id)) return new("catalog.unknown", group.Name, id ?? "null"); // the file may hold nulls
        }
        return null;
    }

    private static Msg? ProblemIn(ProgramDef program)
    {
        if (program.Verify.Any(string.IsNullOrWhiteSpace)) return new("catalog.emptyVerify", program.Name);
        if (program.Action is null && program.Steps.Count == 0) return new("catalog.noFile", program.Name);

        foreach (var step in program.Steps.Where(s => s.WingetId is null))
        {
            if (string.IsNullOrWhiteSpace(step.File)) return new("catalog.noFile", program.Name);
            if (!CommandBuilder.IsSupported(step.File)) return new("catalog.badType", program.Name, step.File);
            if (CommandBuilder.IsZip(step.File) && string.IsNullOrWhiteSpace(step.ExtractTo)) return new("catalog.noExtract", program.Name);
        }
        return null;
    }
}
