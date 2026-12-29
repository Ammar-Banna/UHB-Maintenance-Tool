namespace UhbTool.Core;

public enum Outcome { Succeeded, Skipped, Failed, NotRun }

public sealed record TaskResult(ProgramDef Program, Outcome Outcome, Msg Detail, TimeSpan Duration = default, bool RestartNeeded = false)
{
    /// <summary>Where a program without a verification path was found after installing, to be remembered.</summary>
    public string? LearnedPath { get; init; }
}

/// <summary>Result is null while the task is running.</summary>
public sealed record RunEvent(ProgramDef Program, int Index, int Total, Msg Activity, TaskResult? Result = null);
