using System.Diagnostics;

namespace UhbTool.Core;

public enum Outcome { Succeeded, Skipped, Failed, NotRun }

public sealed record TaskResult(ProgramDef Program, Outcome Outcome, Msg Detail, TimeSpan Duration, bool RestartNeeded = false)
{
    /// <summary>Where a program without a verification path was found after installing, to be remembered.</summary>
    public string? LearnedPath { get; init; }
}

/// <summary>Result is null while the task is running.</summary>
public sealed record RunEvent(ProgramDef Program, int Index, int Total, Msg Activity, TaskResult? Result = null);

public sealed class RunControl
{
    private readonly CancellationTokenSource _abort = new();
    public bool StopAfterCurrent { get; private set; }
    public CancellationToken Abort => _abort.Token;

    /// <summary>Lets the current task finish, then stops.</summary>
    public void Stop() => StopAfterCurrent = true;

    /// <summary>Ends the current installer too.</summary>
    public void StopNow() { StopAfterCurrent = true; _abort.Cancel(); }
}

public sealed class RunEngine(IHost host, IReadOnlyDictionary<string, IBuiltInAction> actions, TaskInspector inspector)
{
    /// <summary>Some installers exit while a child process is still working.</summary>
    public TimeSpan VerifyWait { get; init; } = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan LearnWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    /// <summary>Tasks that need the technician first; then installers; then the desktop, which tidies up after them; disk partitioning last.</summary>
    public static List<ProgramDef> Order(IEnumerable<ProgramDef> programs) =>
        programs.OrderBy(p => p.Interactive ? 0 : p.Sensitive ? 3 : p.Action == "desktop" ? 2 : 1).ToList();

    public async Task<List<TaskResult>> RunAsync(IEnumerable<ProgramDef> programs, RunInputs inputs, Action<RunEvent> report, RunControl control)
    {
        var ordered = Order(programs);
        var results = new List<TaskResult>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var program = ordered[i];
            TaskResult result;
            if (control.StopAfterCurrent)
            {
                result = new(program, Outcome.NotRun, new("result.notRun"), TimeSpan.Zero);
            }
            else
            {
                report(new(program, i, ordered.Count, new("run.working")));
                result = await RunOneAsync(program, inputs, a => report(new(program, i, ordered.Count, a)), control.Abort);
            }
            results.Add(result);
            report(new(program, i, ordered.Count, result.Detail, result));
        }
        return results;
    }

    private async Task<TaskResult> RunOneAsync(ProgramDef program, RunInputs inputs, Action<Msg> activity, CancellationToken abort)
    {
        var clock = Stopwatch.StartNew();
        TaskResult Done(Outcome outcome, Msg detail, bool restart = false) => new(program, outcome, detail, clock.Elapsed, restart);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(abort);
        limit.CancelAfter(TimeSpan.FromMinutes(program.TimeoutMinutes));
        try
        {
            var inspection = inspector.Inspect(program);
            if (inspection.State == TaskState.Installed) return Done(Outcome.Skipped, inspection.Detail);
            if (inspection.State != TaskState.Ready) return Done(Outcome.Failed, inspection.Detail);

            if (program.Action is { } name)
            {
                var action = await actions[name].RunAsync(inputs, limit.Token);
                return Done(action.Ok ? Outcome.Succeeded : Outcome.Failed, action.Detail, action.RestartNeeded);
            }

            var newProgram = program.Verify.Count == 0 ? host.WatchForNewProgram(program.Name) : null;
            var restart = false;
            int? oddCode = null;
            foreach (var step in program.Steps)
            {
                var path = inspector.FullPath(step.File);
                if (step.WingetId is null && !host.FileExists(path)) continue; // optional: Inspect checked the required ones
                activity(program.Interactive ? new("run.interactive") : new("run.installing"));

                if (step.WingetId is null && CommandBuilder.IsZip(step.File))
                {
                    await host.ExtractZipAsync(path, step.ExtractTo!, limit.Token);
                    if (step.Shortcut is { } target) host.CreateDesktopShortcut(target, program.Name);
                    continue;
                }

                var code = await host.RunAsync(CommandBuilder.Build(step, path), limit.Token);
                if (code is 3010 or 1641) restart = true;
                else if (code == 1602) return Done(Outcome.Failed, new("result.userCancelled"));
                else if (code == 1618) return Done(Outcome.Failed, new("result.installerBusy"));
                else if (code == 1638) return Done(Outcome.Failed, new("result.otherVersion"));
                else if (code == 2359302) return Done(Outcome.Skipped, new("state.installed")); // Windows Update: already there
                else if (code == -2145124329) return Done(Outcome.Failed, new("result.notApplicable"));
                else if (code != 0) oddCode = code;
            }

            if (newProgram is not null && await FindAsync(newProgram, limit.Token) is { } learned)
                return Done(Outcome.Succeeded, oddCode is { } note ? new("result.okWithCode", note) : new("result.learned"), restart) with { LearnedPath = learned };
            if (program.Verify.Count == 0)
                return oddCode is { } c ? Done(Outcome.Failed, new("result.exitCode", c), restart) : Done(Outcome.Succeeded, new("result.unverified"), restart);

            // A reported error is not worth a long wait, but the code alone is not proof of failure.
            activity(new("run.verifying"));
            if (await WaitUntilInstalledAsync(program, oddCode is null ? VerifyWait : TimeSpan.Zero, limit.Token))
                return Done(Outcome.Succeeded, oddCode is { } odd ? new("result.okWithCode", odd) : new("result.ok"), restart);
            return Done(Outcome.Failed, oddCode is { } bad ? new("result.exitCode", bad) : new("result.notFound", string.Join(", ", program.Verify)), restart);
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested)
        {
            return Done(Outcome.Failed, new("result.stopped"));
        }
        catch (OperationCanceledException)
        {
            return Done(Outcome.Failed, new("result.timeout", program.TimeoutMinutes));
        }
        catch (Exception e)
        {
            // One broken installer must not end the whole run.
            return Done(Outcome.Failed, new("result.error", e.Message));
        }
    }

    private async Task<string?> FindAsync(Func<string?> newProgram, CancellationToken cancel)
    {
        for (var waited = TimeSpan.Zero; ; waited += PollInterval)
        {
            if (newProgram() is { } path) return path;
            if (waited >= LearnWait) return null;
            await host.DelayAsync(PollInterval, cancel);
        }
    }

    private async Task<bool> WaitUntilInstalledAsync(ProgramDef program, TimeSpan wait, CancellationToken cancel)
    {
        for (var waited = TimeSpan.Zero; ; waited += PollInterval)
        {
            if (inspector.IsInstalled(program)) return true;
            if (waited >= wait) return false;
            await host.DelayAsync(PollInterval, cancel);
        }
    }
}
