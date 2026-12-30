using UhbTool.Core;

public class EngineTests
{
    private sealed class FakeHost : IHost
    {
        public HashSet<string> Present = [];
        public HashSet<string> MissingFiles = [];
        public List<Command> Ran = [];
        public List<string> Extracted = [];
        public TimeSpan Waited;
        public Func<Command, CancellationToken, Task<int>> OnRun = (_, _) => Task.FromResult(0);
        public Action<FakeHost> OnDelay = _ => { };

        public bool FileExists(string path) => !MissingFiles.Contains(Path.GetFileName(path));
        public bool IsPresent(string path) => Present.Contains(path);
        public Task<int> RunAsync(Command c, CancellationToken ct) { Ran.Add(c); return OnRun(c, ct); }
        public Task ExtractZipAsync(string zip, string to, CancellationToken ct) { Extracted.Add(to); return Task.CompletedTask; }
        public void CreateDesktopShortcut(string target, string name) { }
        public NewProgram? Appeared;
        public Func<NewProgram?> WatchForNewProgram(string hint) => () => Appeared;
        public Task DelayAsync(TimeSpan t, CancellationToken ct) { ct.ThrowIfCancellationRequested(); Waited += t; OnDelay(this); return Task.CompletedTask; }
    }

    private sealed class FakeAction : IBuiltInAction
    {
        public Msg? Block;
        public bool IsDone() => false;
        public Msg? Blocker() => Block;
        public Task<ActionResult> RunAsync(RunInputs i, CancellationToken c) => Task.FromResult(new ActionResult(true, new("settings.done")));
    }

    private readonly FakeHost _host = new();
    private readonly FakeAction _action = new();
    private readonly RunControl _control = new();
    private readonly List<RunEvent> _events = [];

    private static ProgramDef App(string id) => new() { Id = id, Name = id, Steps = [new() { File = id + ".exe" }], Verify = ["path-" + id] };

    /// <summary>Makes every installer actually install its program.</summary>
    private void InstallersWork() => _host.OnRun = (c, _) =>
    {
        _host.Present.Add("path-" + Path.GetFileNameWithoutExtension(c.FileName));
        return Task.FromResult(0);
    };

    /// <summary>Every time limit is over at once.</summary>
    private sealed class ImpatientTime : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime == Timeout.InfiniteTimeSpan ? dueTime : TimeSpan.Zero, period);
    }

    private Task<List<TaskResult>> Run(params ProgramDef[] programs) => RunWith(null, programs);

    private Task<List<TaskResult>> RunWith(TimeProvider? time, params ProgramDef[] programs)
    {
        var actions = new Dictionary<string, IBuiltInAction> { ["act"] = _action };
        return new RunEngine(_host, actions, new TaskInspector(_host, actions, "/usb/setup files"), time)
            .RunAsync(programs, new(), _events.Add, _control);
    }

    [Fact]
    public void Builds_commands_for_paths_with_spaces()
    {
        InstallStep s = new() { Arguments = "/qn" };
        Assert.Equal("/i \"/a b/x.msi\" /qn", CommandBuilder.Build(s, "/a b/x.msi").Arguments);
        Assert.Equal(new Command("/a b/x.EXE", "/qn", Path.GetDirectoryName("/a b/x.EXE")), CommandBuilder.Build(s, "/a b/x.EXE"));
        Assert.Contains("-File \"/a b/x.ps1\" /qn", CommandBuilder.Build(s, "/a b/x.ps1").Arguments);
    }

    [Fact]
    public async Task Installs_and_verifies()
    {
        InstallersWork();
        var r = Assert.Single(await Run(App("a")));
        Assert.Equal((Outcome.Succeeded, "result.ok"), (r.Outcome, r.Detail.Key));
        Assert.Same(r, _events[^1].Result);
    }

    [Fact]
    public async Task Skips_what_is_installed_without_running_it()
    {
        _host.Present.Add("path-a");
        Assert.Equal(Outcome.Skipped, (await Run(App("a")))[0].Outcome);
        Assert.Empty(_host.Ran);
    }

    [Fact]
    public async Task Clean_exit_without_the_program_is_a_failure()
    {
        var r = (await Run(App("a")))[0];
        Assert.Equal((Outcome.Failed, "result.notFound"), (r.Outcome, r.Detail.Key));
    }

    [Fact]
    public async Task Waits_for_installers_that_exit_early()
    {
        _host.OnDelay = h => { if (h.Waited > TimeSpan.FromSeconds(20)) h.Present.Add("path-a"); };
        Assert.Equal(Outcome.Succeeded, (await Run(App("a")))[0].Outcome);
    }

    [Fact]
    public async Task One_failure_does_not_stop_the_rest()
    {
        InstallersWork();
        var work = _host.OnRun;
        _host.OnRun = (c, t) => c.FileName.Contains("bad") ? throw new IOException("boom") : work(c, t);
        var r = await Run(App("bad"), App("b"));
        Assert.Equal([Outcome.Failed, Outcome.Succeeded], r.Select(x => x.Outcome));
        Assert.Contains("boom", r[0].Detail.In("en"));
    }

    [Theory]
    [InlineData(1602, "result.userCancelled")]
    [InlineData(1638, "result.otherVersion")]
    [InlineData(1603, "result.exitCode")]
    public async Task Explains_exit_codes(int code, string key)
    {
        _host.OnRun = (_, _) => Task.FromResult(code);
        var r = (await Run(App("a")))[0];
        Assert.Equal((Outcome.Failed, key), (r.Outcome, r.Detail.Key));
        Assert.Equal(TimeSpan.Zero, _host.Waited);
    }

    [Fact]
    public async Task Waits_while_windows_is_busy_with_another_installation()
    {
        InstallersWork();
        var work = _host.OnRun;
        _host.OnRun = (c, t) => _host.Ran.Count < 3 ? Task.FromResult(1618) : work(c, t);
        Assert.Equal(Outcome.Succeeded, (await Run(App("a")))[0].Outcome);
        Assert.Contains(_events, e => e.Activity.Key == "run.waitingForWindows");

        _host.OnRun = (_, _) => Task.FromResult(1618);
        var r = (await Run(App("b")))[0];
        Assert.Equal((Outcome.Failed, "result.installerBusy"), (r.Outcome, r.Detail.Key));
    }

    [Fact]
    public async Task Already_installed_covers_only_its_own_step_and_keeps_the_restart()
    {
        ProgramDef two = App("a") with { Steps = [new() { File = "1.msu" }, new() { File = "a.exe" }] };
        _host.OnRun = (c, _) =>
        {
            if (c.FileName == "wusa.exe") return Task.FromResult(2359302);
            _host.Present.Add("path-a");
            return Task.FromResult(3010);
        };
        var r = (await Run(two))[0];
        Assert.Equal((Outcome.Succeeded, true, 2), (r.Outcome, r.RestartNeeded, _host.Ran.Count));

        _host.Present.Clear();
        Assert.Equal(Outcome.Skipped, (await Run(two with { Steps = [new() { File = "1.msu" }] }))[0].Outcome);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(int.MaxValue)]
    public async Task A_strange_time_limit_does_not_stop_the_run(int minutes)
    {
        InstallersWork();
        var r = await Run(App("a") with { TimeoutMinutes = minutes }, App("b"));
        Assert.All(r, x => Assert.Equal(Outcome.Succeeded, x.Outcome));
    }

    [Fact]
    public async Task Restart_code_counts_as_success()
    {
        _host.OnRun = (_, _) => { _host.Present.Add("path-a"); return Task.FromResult(3010); };
        var r = (await Run(App("a")))[0];
        Assert.True(r is { Outcome: Outcome.Succeeded, RestartNeeded: true });
    }

    [Fact]
    public async Task Hung_installer_hits_its_time_limit()
    {
        _host.OnRun = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return 0; };
        var r = await RunWith(new ImpatientTime(), App("a"), App("b"));
        Assert.All(r, x => Assert.Equal("result.timeout", x.Detail.Key));
    }

    [Fact]
    public async Task Stop_lets_the_current_task_finish()
    {
        InstallersWork();
        var work = _host.OnRun;
        _host.OnRun = (c, t) => { _control.Stop(); return work(c, t); };
        Assert.Equal([Outcome.Succeeded, Outcome.NotRun], (await Run(App("a"), App("b"))).Select(x => x.Outcome));
    }

    [Fact]
    public async Task Stop_now_ends_the_current_task()
    {
        _host.OnRun = async (_, ct) => { _control.StopNow(); await Task.Delay(Timeout.Infinite, ct); return 0; };
        var r = await Run(App("a"), App("b"));
        Assert.Equal("result.stopped", r[0].Detail.Key);
        Assert.Equal(Outcome.NotRun, r[1].Outcome);
    }

    [Fact]
    public void Orders_technician_tasks_first_and_disk_last()
    {
        var order = RunEngine.Order([App("disk") with { Sensitive = true }, App("auto"), App("logo") with { Sensitive = true, Interactive = true }]);
        Assert.Equal(["logo", "auto", "disk"], order.Select(p => p.Id));
    }

    [Fact]
    public async Task Learns_where_a_new_program_was_installed()
    {
        _host.OnDelay = h => { if (h.Waited > TimeSpan.FromSeconds(5)) h.Appeared = new("found", IsCertain: true); }; // registered a little late
        var r = (await Run(App("a") with { Verify = [] }))[0];
        Assert.Equal((Outcome.Succeeded, "found"), (r.Outcome, r.LearnedPath));

        _host.Appeared = null;
        _host.OnDelay = _ => { };
        Assert.Equal("result.unverified", (await Run(App("a") with { Verify = [] }))[0].Detail.Key);
    }

    [Fact]
    public async Task An_unrelated_program_is_no_proof_after_an_error()
    {
        _host.Appeared = new("other", IsCertain: false);
        Assert.Equal("other", (await Run(App("a") with { Verify = [] }))[0].LearnedPath);
        _host.OnRun = (_, _) => Task.FromResult(1603);
        var r = (await Run(App("a") with { Verify = [] }))[0];
        Assert.Equal((Outcome.Failed, null), (r.Outcome, r.LearnedPath));
    }

    [Fact]
    public async Task Scripts_that_need_the_technician_have_a_window()
    {
        ProgramDef script = App("a") with { Steps = [new() { File = "a.cmd" }] };
        await Run(script, script with { Interactive = true });
        Assert.Equal([false, true], _host.Ran.Select(c => c.Hidden)); // the technician's tasks come first
    }

    [Fact]
    public void Tidies_the_desktop_after_every_installer() =>
        Assert.Equal(["a", "desk", "disk"], RunEngine.Order([App("desk") with { Action = "desktop" }, App("disk") with { Sensitive = true }, App("a")]).Select(p => p.Id));

    [Fact]
    public async Task Missing_required_file_fails_but_optional_is_skipped()
    {
        _host.MissingFiles = ["opt.msi"];
        ProgramDef p = App("a") with { Steps = [new() { File = "opt.msi", Optional = true }, new() { File = "a.exe" }] };
        InstallersWork();
        Assert.Equal(Outcome.Succeeded, (await Run(p))[0].Outcome);
        Assert.Single(_host.Ran);

        var missing = (await Run(p with { Verify = [], Steps = [new() { File = "opt.msi", Optional = true }] }))[0];
        Assert.Equal("state.missing", missing.Detail.Key);
    }

    [Fact]
    public async Task Extracts_zip_programs()
    {
        await Run(App("z") with { Steps = [new() { File = "z.zip", ExtractTo = "dest" }] });
        Assert.Equal(["dest"], _host.Extracted);
        Assert.Empty(_host.Ran);
    }

    [Fact]
    public async Task Runs_built_in_actions_and_respects_blockers()
    {
        ProgramDef p = new() { Id = "x", Name = "x", Action = "act" };
        Assert.Equal(Outcome.Succeeded, (await Run(p))[0].Outcome);
        _action.Block = new("disk.mbrFull");
        Assert.Equal("disk.mbrFull", (await Run(p))[0].Detail.Key);
        Assert.Equal("state.unknownAction", (await Run(p with { Action = "nope" }))[0].Detail.Key);
    }
}
