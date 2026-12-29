namespace UhbTool.Core;

/// <summary>A task done by the tool itself rather than by an installer.</summary>
public interface IBuiltInAction
{
    bool IsDone();

    /// <summary>What prevents the action from running on this device, or null.</summary>
    Msg? Blocker();

    Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel);
}

public sealed record ActionResult(bool Ok, Msg Detail, bool RestartNeeded = false);

/// <summary>Answers collected before the run starts, so nothing blocks it half way.</summary>
public sealed record RunInputs
{
    public string? AdminPassword { get; init; }
    public DiskPlan? DiskPlan { get; init; }
}
