namespace UhbTool.Core;

public enum TaskState { Ready, Installed, MissingFiles, Blocked }

public sealed record Inspection(TaskState State, Msg Detail);

/// <summary>Works out what would happen to a task before anything runs.</summary>
public sealed class TaskInspector(IHost host, IReadOnlyDictionary<string, IBuiltInAction> actions, string setupFolder)
{
    public string FullPath(string file) =>
        Path.Combine(setupFolder, file.Replace('\\', Path.DirectorySeparatorChar));

    public bool IsInstalled(ProgramDef program) => program.Verify.Any(host.IsPresent);

    public Inspection Inspect(ProgramDef program)
    {
        if (program.Action is { } name)
        {
            if (!actions.TryGetValue(name, out var action)) return new(TaskState.Blocked, new("state.unknownAction", name));
            if (action.IsDone()) return new(TaskState.Installed, new("state.done"));
            if (action.Blocker() is { } blocker) return new(TaskState.Blocked, blocker);
            return new(TaskState.Ready, new("state.ready"));
        }

        if (IsInstalled(program)) return new(TaskState.Installed, new("state.installed"));

        var files = program.Steps.Where(s => s.WingetId is null).ToList();
        var missing = files.Where(s => !s.Optional && !host.FileExists(FullPath(s.File))).Select(s => s.File).ToList();
        if (missing.Count == 0 && files.Count > 0 && files.All(s => !host.FileExists(FullPath(s.File))))
            missing.Add(files[0].File); // every step is optional, but at least one is needed
        return missing.Count > 0
            ? new(TaskState.MissingFiles, new("state.missing", string.Join(", ", missing)))
            : new(TaskState.Ready, new("state.ready"));
    }
}
