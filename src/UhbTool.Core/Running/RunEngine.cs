using System.Diagnostics;

namespace UhbTool.Core;

/// <summary>Runs tasks one after another and checks each result. One failure never stops the rest.</summary>
public sealed class RunEngine(IHost host, IReadOnlyDictionary<string, IBuiltInAction> actions, TaskInspector inspector, TimeProvider? time = null)
{
    /// <summary>Some installers exit while a child process is still working.</summary>
    private static readonly TimeSpan VerifyWait = TimeSpan.FromSeconds(90);
    /// <summary>A new program can be registered a little after its installer ends.</summary>
    private static readonly TimeSpan LearnWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    /// <summary>How long to wait for another installation, such as an update Windows started by itself.</summary>
    private static readonly TimeSpan BusyWait = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BusyInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Tasks that need the technician first; then installers; then the desktop, which tidies up after them; disk partitioning last.
    /// </summary>
    public static List<ProgramDef> Order(IEnumerable<ProgramDef> programs)
    {
        return programs.OrderBy(Position).ToList();

        static int Position(ProgramDef program) => program switch
        {
            { Interactive: true } => 0,
            { Sensitive: true } => 3,
            { Action: "desktop" } => 2,
            _ => 1,
        };
    }

    public async Task<List<TaskResult>> RunAsync(IEnumerable<ProgramDef> programs, RunInputs inputs, Action<RunEvent> report, RunControl control)
    {
        var ordered = Order(programs);
        var results = new List<TaskResult>();
        foreach (var (index, program) in ordered.Index())
        {
            void Report(Msg activity, TaskResult? result = null) => report(new(program, index, ordered.Count, activity, result));

            TaskResult result;
            if (control.StopAfterCurrent)
            {
                result = new(program, Outcome.NotRun, new("result.notRun"));
            }
            else
            {
                Report(new("run.working"));
                result = await RunOneAsync(program, inputs, activity => Report(activity), control.Abort);
            }
            results.Add(result);
            Report(result.Detail, result);
        }
        return results;
    }

    /// <summary>Never throws: whatever goes wrong becomes the task's result.</summary>
    private async Task<TaskResult> RunOneAsync(ProgramDef program, RunInputs inputs, Action<Msg> activity, CancellationToken abort)
    {
        var clock = Stopwatch.StartNew();
        TaskResult result;
        try
        {
            using var limit = new CancellationTokenSource(program.TimeLimit, time ?? TimeProvider.System);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(abort, limit.Token);
            result = await ExecuteAsync(program, inputs, activity, either.Token);
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested) { result = Failed(program, new("result.stopped")); }
        catch (OperationCanceledException) { result = Failed(program, new("result.timeout", program.TimeLimit.TotalMinutes)); }
        catch (Exception e) { result = Failed(program, new("result.error", e.Message)); }
        return result with { Duration = clock.Elapsed };
    }

    private async Task<TaskResult> ExecuteAsync(ProgramDef program, RunInputs inputs, Action<Msg> activity, CancellationToken cancel)
    {
        var inspection = inspector.Inspect(program);
        if (inspection.State == TaskState.Installed) return new(program, Outcome.Skipped, inspection.Detail);
        if (inspection.State != TaskState.Ready) return Failed(program, inspection.Detail);

        if (program.Action is { } name)
        {
            var action = await actions[name].RunAsync(inputs, cancel);
            return new(program, action.Ok ? Outcome.Succeeded : Outcome.Failed, action.Detail, RestartNeeded: action.RestartNeeded);
        }
        return await InstallAsync(program, activity, cancel);
    }

    private async Task<TaskResult> InstallAsync(ProgramDef program, Action<Msg> activity, CancellationToken cancel)
    {
        var findNew = program.Verify.Count == 0 ? host.WatchForNewProgram(ProgramNames.HintFor(program)) : null;

        var steps = await RunStepsAsync(program, activity, cancel);
        if (steps.Refusal is { } reason) return Failed(program, reason, steps.RestartNeeded);
        if (steps.AlreadyInstalled) return new(program, Outcome.Skipped, new("state.installed"));

        activity(new("run.verifying"));
        return findNew is null
            ? await VerifyAsync(program, steps, cancel)
            : await LearnAsync(program, steps, findNew, cancel);
    }

    /// <param name="Refusal">Set when a step ended the whole installation.</param>
    /// <param name="UnclearCode">An error code that is not proof of failure.</param>
    /// <param name="AlreadyInstalled">Every step that ran said so.</param>
    private sealed record StepsResult(Msg? Refusal, int? UnclearCode, bool RestartNeeded, bool AlreadyInstalled);

    private async Task<StepsResult> RunStepsAsync(ProgramDef program, Action<Msg> activity, CancellationToken cancel)
    {
        var (restart, ran, alreadyInstalled) = (false, 0, 0);
        int? unclear = null;
        foreach (var step in program.Steps)
        {
            var path = inspector.FullPath(step.File);
            // Only optional files can be missing here; the inspection checked the others.
            if (step.WingetId is null && !host.FileExists(path)) continue;

            activity(new(program.Interactive ? "run.interactive" : "run.installing"));
            ran++;
            if (step.WingetId is null && CommandBuilder.IsZip(step.File))
            {
                await host.ExtractZipAsync(path, step.ExtractTo!, cancel);
                if (step.Shortcut is { } target) host.CreateDesktopShortcut(target, program.Name);
                continue;
            }

            var code = await RunWhenFreeAsync(CommandBuilder.Build(step, path, program.Interactive), activity, cancel);
            switch (ExitCode.Meaning(code))
            {
                case ExitMeaning.RestartNeeded: restart = true; break;
                case ExitMeaning.AlreadyInstalled: alreadyInstalled++; break;
                case ExitMeaning.Unclear: unclear = code; break;
                case ExitMeaning.Busy or ExitMeaning.Refused: return new(ExitCode.Reason(code), null, restart, false);
            }
        }
        return new(null, unclear, restart, ran > 0 && alreadyInstalled == ran);
    }

    /// <summary>Tries again while Windows is busy with another installation.</summary>
    private async Task<int> RunWhenFreeAsync(Command command, Action<Msg> activity, CancellationToken cancel)
    {
        for (var waited = TimeSpan.Zero; ; waited += BusyInterval)
        {
            var code = await host.RunAsync(command, cancel);
            if (ExitCode.Meaning(code) != ExitMeaning.Busy || waited >= BusyWait) return code;
            activity(new("run.waitingForWindows"));
            await host.DelayAsync(BusyInterval, cancel);
        }
    }

    private async Task<TaskResult> VerifyAsync(ProgramDef program, StepsResult steps, CancellationToken cancel)
    {
        // A reported error is not worth a long wait, but the code alone is not proof of failure.
        var wait = steps.UnclearCode is null ? VerifyWait : TimeSpan.Zero;
        for (var waited = TimeSpan.Zero; ; waited += PollInterval)
        {
            if (inspector.IsInstalled(program))
                return Succeeded(program, steps, new("result.ok"));
            if (waited >= wait)
                return Failed(program, CodeOr(steps, new("result.notFound", string.Join(", ", program.Verify))), steps.RestartNeeded);
            await host.DelayAsync(PollInterval, cancel);
        }
    }

    /// <summary>For a program without a verification path: finds what Windows registered.</summary>
    private async Task<TaskResult> LearnAsync(ProgramDef program, StepsResult steps, Func<NewProgram?> findNew, CancellationToken cancel)
    {
        var found = findNew();
        for (var waited = TimeSpan.Zero; found is not { IsCertain: true } && waited < LearnWait; waited += PollInterval)
        {
            await host.DelayAsync(PollInterval, cancel);
            found = findNew();
        }

        // After an error, something unrelated that appeared proves nothing.
        if (found is not null && (found.IsCertain || steps.UnclearCode is null))
            return Succeeded(program, steps, new("result.learned")) with { LearnedPath = found.VerifyPath };
        return steps.UnclearCode is null
            ? Succeeded(program, steps, new("result.unverified"))
            : Failed(program, CodeOr(steps, new("result.unverified")), steps.RestartNeeded);
    }

    private static TaskResult Succeeded(ProgramDef program, StepsResult steps, Msg detail) =>
        new(program, Outcome.Succeeded, steps.UnclearCode is { } code ? new("result.okWithCode", code) : detail, RestartNeeded: steps.RestartNeeded);

    private static TaskResult Failed(ProgramDef program, Msg detail, bool restart = false) =>
        new(program, Outcome.Failed, detail, RestartNeeded: restart);

    private static Msg CodeOr(StepsResult steps, Msg otherwise) =>
        steps.UnclearCode is { } code ? new("result.exitCode", code) : otherwise;
}
