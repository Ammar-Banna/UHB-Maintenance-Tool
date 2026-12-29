namespace UhbTool.Core;

public enum TaskState { Ready, Installed, MissingFiles, Blocked }

public sealed record Inspection(TaskState State, Msg Detail);

/// <summary>Works out what would happen to a task before anything runs.</summary>
public sealed class TaskInspector(IHost host, IReadOnlyDictionary<string, IBuiltInAction> actions, string setupFolder)
{
    public string FullPath(string file) => SetupFiles.Resolve(setupFolder, file);

    public bool IsInstalled(ProgramDef program) => program.Verify.Any(host.IsPresent);

    public Inspection Inspect(ProgramDef program) =>
        program.Action is { } name ? InspectAction(name) : InspectInstaller(program);

    private Inspection InspectAction(string name)
    {
        if (!actions.TryGetValue(name, out var action)) return new(TaskState.Blocked, new("state.unknownAction", name));
        if (action.IsDone()) return new(TaskState.Installed, new("state.done"));
        if (action.Blocker() is { } blocker) return new(TaskState.Blocked, blocker);
        return new(TaskState.Ready, new("state.ready"));
    }

    private Inspection InspectInstaller(ProgramDef program)
    {
        if (IsInstalled(program)) return new(TaskState.Installed, new("state.installed"));

        var missing = MissingFiles(program);
        return missing.Count > 0
            ? new(TaskState.MissingFiles, new("state.missing", string.Join(", ", missing)))
            : new(TaskState.Ready, new("state.ready"));
    }

    private List<string> MissingFiles(ProgramDef program)
    {
        var steps = program.Steps.Where(s => s.WingetId is null).ToList();
        var absent = steps.Where(s => !host.FileExists(FullPath(s.File))).ToList();
        // When every step is optional, at least one is still needed.
        if (steps.Count > 0 && absent.Count == steps.Count && steps.All(s => s.Optional)) return [steps[0].File];
        return absent.Where(s => !s.Optional).Select(s => s.File).ToList();
    }
}
