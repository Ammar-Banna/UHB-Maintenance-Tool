namespace UhbTool.Core;

/// <param name="Hidden">Without a console window. Nobody can then answer a question the program asks.</param>
public sealed record Command(string FileName, string Arguments, string? WorkingDirectory = null, bool Hidden = false);

/// <param name="VerifyPath">What to look for on the next device.</param>
/// <param name="IsCertain">The name fits the program. Otherwise it is only the one new thing that appeared.</param>
public sealed record NewProgram(string VerifyPath, bool IsCertain);

/// <summary>Everything the engine needs from the operating system.</summary>
public interface IHost
{
    bool FileExists(string path);

    /// <summary>Checks one entry of <see cref="ProgramDef.Verify"/>. Environment variables are expanded.</summary>
    bool IsPresent(string verifyPath);

    /// <summary>Runs a program to completion and returns its exit code. Cancelling kills it and its children.</summary>
    Task<int> RunAsync(Command command, CancellationToken cancel);

    /// <summary>Notes what is installed now. The returned function finds the program added since, or null.</summary>
    /// <param name="hint">Words that the program's registered name may contain.</param>
    Func<NewProgram?> WatchForNewProgram(string hint);

    Task ExtractZipAsync(string zip, string destination, CancellationToken cancel);
    void CreateDesktopShortcut(string target, string name);
    Task DelayAsync(TimeSpan time, CancellationToken cancel);
}
