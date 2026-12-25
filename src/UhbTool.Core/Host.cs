namespace UhbTool.Core;

public sealed record Command(string FileName, string Arguments, string? WorkingDirectory = null);

/// <summary>Everything the engine needs from the operating system.</summary>
public interface IHost
{
    bool FileExists(string path);
    /// <summary>Checks a file or folder. Environment variables are expanded; "appx:Name" checks a Store app and "app:Name" the name in Windows' list of programs.</summary>
    bool IsPresent(string verifyPath);
    /// <summary>Runs a program to completion and returns its exit code. Cancelling kills it and its children.</summary>
    Task<int> RunAsync(Command command, CancellationToken cancel);
    /// <summary>Notes what is installed now. The returned function gives the verification path of a program added since, or null.</summary>
    Func<string?> WatchForNewProgram(string name);
    Task ExtractZipAsync(string zip, string destination, CancellationToken cancel);
    void CreateDesktopShortcut(string target, string name);
    Task DelayAsync(TimeSpan time, CancellationToken cancel);
}

/// <summary>Answers collected before the run starts, so nothing blocks it half way.</summary>
public sealed record RunInputs
{
    public string? AdminPassword { get; init; }
    public DiskPlan? DiskPlan { get; init; }
}

public sealed record ActionResult(bool Ok, Msg Detail, bool RestartNeeded = false);

/// <summary>A task done by the tool itself rather than by an installer.</summary>
public interface IBuiltInAction
{
    bool IsDone();
    /// <summary>What prevents the action from running on this device, or null.</summary>
    Msg? Blocker();
    Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel);
}
