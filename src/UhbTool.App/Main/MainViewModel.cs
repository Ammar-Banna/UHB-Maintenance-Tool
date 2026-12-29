using UhbTool.Core;

namespace UhbTool.App;

public enum Phase { Checking, Review, Preparing, Running, Done }

/// <summary>What the main window shows: the tasks of a group, the progress of a run, then its results.</summary>
public sealed class MainViewModel(AppServices services) : Observable
{
    private const string DiskAction = "shrink-disk";
    private const int NewFilesShown = 5;
    private static readonly string Version = typeof(MainViewModel).Assembly.GetName().Version!.ToString(3);

    private List<TaskRow> _rows = [];
    private List<string> _newFiles = [];
    private GroupItem? _group;
    private bool _closeApps;
    private string _technician = services.Settings.Technician;
    private Msg? _notice = services.Store.LoadWarning;
    private int _checkId;

    // The current or last run
    private RunControl? _control;
    private TaskRow? _current;
    private int _finished, _total;
    private Report? _report;

    /// <summary>Raised when the run moves to another task.</summary>
    public event Action<TaskRow>? Moved;

    // ---- State ----

    public Phase Phase { get; private set; } = Phase.Review;
    public bool Idle => Phase is Phase.Review or Phase.Done;
    public bool InReview => Phase is Phase.Checking or Phase.Review or Phase.Preparing;
    public bool InRun => Phase == Phase.Running;
    public bool InDone => Phase == Phase.Done;

    public List<GroupItem> Groups { get; private set; } = services.Catalog.Groups.Select(g => new GroupItem(g)).ToList();
    public List<Section> Sections { get; private set; } = [];
    public string? ReportPath { get; private set; }
    public ProgramDef? Current => _current?.Program;

    public GroupItem? Group
    {
        get => _group;
        set { if (value is not null && Set(ref _group, value)) _ = CheckAsync(); }
    }

    public bool CloseApps { get => _closeApps; set => Set(ref _closeApps, value); }
    public string Technician { get => _technician; set => Set(ref _technician, value); }

    public List<ProgramDef> Selected => _rows.Where(r => r.Selected).Select(r => r.Program).ToList();
    public List<ProgramDef> Unfinished =>
        _report?.Results.Where(r => r.Outcome is Outcome.Failed or Outcome.NotRun).Select(r => r.Program).ToList() ?? [];

    private IEnumerable<TaskRow> Selectable => _rows.Where(r => r.IsReady && !r.Program.Sensitive);
    private bool AllSelected => Selectable.Any() && Selectable.All(r => r.Selected);

    // ---- Buttons ----

    public bool CanStart => Phase == Phase.Review && Selected.Count > 0;
    public bool CanStop => InRun && _control is { Abort.IsCancellationRequested: false };
    public bool CanRestart => InDone && _report!.RestartNeeded;
    public bool HasReport => ReportPath is not null;
    public bool HasFailures => InDone && Unfinished.Count > 0;
    public bool ShowProgress => InRun || InDone;
    public double Progress => _total == 0 ? 0 : (double)_finished / _total;

    // ---- Texts ----

    public string WindowTitle => $"{Loc.Get("app.title")} {Version}";
    public string Title => InDone ? Loc.Get("done.title") : _group?.Name ?? Loc.Get("app.title");

    public string Subtitle => Phase switch
    {
        Phase.Checking => Loc.Get("review.checking"),
        Phase.Running => $"{Loc.Get("run.progress", Math.Min(_finished + 1, _total), _total)}  {_current?.Name}",
        Phase.Done => Loc.Get(_report!.Summary),
        _ when _rows.Count == 0 => "",
        _ => Loc.Get("review.counts", _rows.Count(r => r.IsReady), _rows.Count(r => r.IsInstalled), _rows.Count(r => r.IsUnavailable)),
    };

    public string Notice => string.Join("\n", Notices().Select(Loc.Get));

    public string EmptyText
    {
        get
        {
            if (Groups.Count == 0) return Loc.Get("review.noGroups");
            return _group is { Group.Programs.Count: 0 } ? Loc.Get("review.empty") : "";
        }
    }

    public string StartText => Loc.Get("review.start", Selected.Count);
    public string SelectText => Loc.Get(AllSelected ? "review.clear" : "review.selectAll");
    public string RetryText => Loc.Get("done.retry", Unfinished.Count);
    public string RunNote => _control is { StopAfterCurrent: true } ? Loc.Get("run.stopping") : "";

    private IEnumerable<Msg> Notices()
    {
        if (_notice is not null) yield return _notice;

        if (InReview && _newFiles.Count > 0)
        {
            var more = _newFiles.Count > NewFilesShown ? " …" : "";
            yield return new("review.newFiles", Loc.List(_newFiles.Take(NewFilesShown)) + more);
        }

        if (InDone && _report!.RestartNeeded) yield return new("report.restart");

        var forOneAccount = _rows.Where(r => r.Program.PerUser).Select(r => r.Name).ToList();
        if (!InDone && services.OtherUser is { } other && forOneAccount.Count > 0)
            yield return new("account.other", Environment.UserName, other, Loc.List(forOneAccount));

        if (services.IsDemo) yield return new("app.demo");
    }

    // ---- Review ----

    public void SelectionChanged()
    {
        Changed(nameof(CanStart));
        Changed(nameof(StartText));
        Changed(nameof(SelectText));
    }

    /// <summary>Selecting leaves sensitive tasks alone; clearing clears everything.</summary>
    public void ToggleAll()
    {
        var select = !AllSelected;
        foreach (var row in select ? Selectable.ToList() : _rows) row.Selected = select;
    }

    public void Notify(Msg? message)
    {
        _notice = message;
        Changed(nameof(Notice));
    }

    /// <summary>Redraws everything, for example after switching language.</summary>
    public void Redraw()
    {
        // New copies, because the lists only draw again what has changed.
        var (groups, group) = (Groups, _group);
        Groups = [.. groups.Select(g => g with { })];
        _group = group is null ? null : Groups[groups.IndexOf(group)];
        Sections = [.. Sections.Select(s => s with { })];
        RefreshScreen();
    }

    /// <summary>Shows the programs and groups again after they were edited.</summary>
    public void ReloadCatalog()
    {
        var id = _group?.Group.Id;
        Groups = services.Catalog.Groups.Select(g => new GroupItem(g)).ToList();
        _group = Groups.FirstOrDefault(g => g.Group.Id == id) ?? Groups.FirstOrDefault();
        _notice = services.Store.LoadWarning;
        if (_group is null) (_rows, Sections, _report, Phase) = ([], [], null, Phase.Review);
        ChangedAll();
        _ = CheckAsync();
    }

    /// <summary>Reads the state of every task in the group. Only the latest check may update the screen.</summary>
    /// <param name="select">Ids to select afterwards. When null, everything ready that is not sensitive.</param>
    public async Task CheckAsync(IReadOnlySet<string>? select = null)
    {
        if (_group is null) return;
        var id = ++_checkId;
        Phase = Phase.Checking;
        (_report, ReportPath) = (null, null);
        var rows = _rows = services.Catalog.ProgramsOf(_group.Group).Select(p => new TaskRow(p, this)).ToList();
        Sections = SectionsByKind();
        _newFiles = services.NewPrograms().Select(p => p.File).ToList();
        ChangedAll();

        // Reading the disk can take half a minute, so the other tasks do not wait for it.
        var disk = rows.Where(r => r.Program.Action == DiskAction).ToList();
        await Task.WhenAll(rows.Except(disk).Select(InspectAsync));
        var diskCheck = Task.WhenAll(disk.Select(InspectAsync));
        if (select is not null) await diskCheck; // a retry needs the full picture
        if (id != _checkId) return;

        Phase = Phase.Review;
        foreach (var row in rows) row.Selected = select?.Contains(row.Program.Id) ?? !row.Program.Sensitive;
        RefreshScreen();

        await diskCheck;
        if (id == _checkId && InReview) ChangedAll();
    }

    /// <summary>Between pressing start and the first task: nothing on the screen may change.</summary>
    public void SetPreparing(bool on)
    {
        Phase = on ? Phase.Preparing : Phase.Review;
        RefreshScreen();
    }

    private async Task InspectAsync(TaskRow row)
    {
        row.Inspection = await Task.Run(() =>
        {
            try { return services.Inspector.Inspect(row.Program); }
            catch (Exception e) { return new(TaskState.Blocked, new("result.error", e.Message)); }
        });
        row.ChangedAll();
    }

    private List<Section> SectionsByKind()
    {
        var kinds = _rows.ToLookup(r => r.Program switch
        {
            { Sensitive: true } => "section.sensitive",
            { Interactive: true } => "section.interactive",
            _ => "section.automatic",
        });
        return SectionsFrom(kinds, ["section.interactive", "section.automatic", "section.sensitive"]);
    }

    private static List<Section> SectionsFrom(ILookup<string, TaskRow> rows, IEnumerable<string> order) =>
        order.Where(rows.Contains).Select(key => new Section(key, rows[key].ToList())).ToList();

    private void RefreshScreen()
    {
        foreach (var row in _rows) row.ChangedAll();
        ChangedAll();
    }

    // ---- Run ----

    public async Task RunAsync(List<ProgramDef> programs, RunInputs inputs)
    {
        var others = OtherTasks(programs);
        var ordered = RunEngine.Order(programs);
        _control = new();
        _rows = ordered.Select(p => new TaskRow(p, this)).ToList();
        Sections = SectionsByKind();
        (_finished, _total, _current) = (0, ordered.Count, null);
        (_report, ReportPath, _notice) = (null, null, null);
        Phase = Phase.Running;
        ChangedAll();

        Power.KeepAwake(true);
        try
        {
            IProgress<RunEvent> progress = new Progress<RunEvent>(OnEvent);
            var control = _control;
            var results = await Task.Run(() => services.Engine.RunAsync(ordered, inputs, progress.Report, control));
            await FinishAsync(results, others);
        }
        catch (Exception e)
        {
            await RecoverAsync(e);
        }
        finally
        {
            Power.KeepAwake(false);
        }
    }

    public void Stop(bool now)
    {
        if (now) _control?.StopNow();
        else _control?.Stop();
        ChangedAll();
    }

    /// <summary>After an unexpected error the tool must stay usable, not wait for a run that has ended.</summary>
    public async Task RecoverAsync(Exception error)
    {
        _notice = new("app.crash", error.Message);
        if (!InDone) Phase = Phase.Review;
        RefreshScreen();
        if (!InDone) await CheckAsync();
    }

    /// <summary>The tasks of the group that are not part of this run, for the device log. Sensitive ones are optional.</summary>
    private List<LoggedTask> OtherTasks(List<ProgramDef> programs)
    {
        var ids = programs.Select(p => p.Id).ToHashSet();
        return _rows
            .Where(r => r.Inspection is not null && !ids.Contains(r.Program.Id))
            .Where(r => r.IsInstalled || !r.Program.Sensitive)
            .Select(r => LoggedTask.For(r.Program, r.IsInstalled ? Outcome.Skipped : Outcome.NotRun))
            .ToList();
    }

    private void OnEvent(RunEvent e)
    {
        if (!InRun) return;
        var row = _rows[e.Index];
        row.Activity = e.Activity;
        row.Result = e.Result;
        row.ChangedAll();

        var hasMoved = e.Result is null && _current != row;
        if (e.Result is null) _current = row;
        else _finished = e.Index + 1;
        ChangedAll();
        if (hasMoved) Moved?.Invoke(row);
    }

    private async Task FinishAsync(List<TaskResult> results, List<LoggedTask> others)
    {
        // Results are the truth; progress events may still be queued.
        foreach (var (row, result) in _rows.Zip(results)) row.Result = result;
        _finished = _total;
        var device = await services.DeviceAsync();
        _report = new(device.Name, _group!.Name, DateTime.Now, results) { Serial = device.Serial, Technician = Technician.Trim() };
        Phase = Phase.Done;
        Sections = SectionsFrom(_rows.ToLookup(r => "outcome." + r.Result!.Outcome), Report.Order.Select(o => "outcome." + o));

        services.Learn(results);
        try { ReportPath = _report.Save(services.ReportsFolder, Loc.Instance.Language); }
        catch (Exception e) when (AppServices.IsFileError(e)) { _notice = new("done.reportFailed", e.Message); }

        var problem = services.Record(LogEntryFor(_report, device, _group.Group, others));
        _notice ??= problem;
        RefreshScreen();
    }

    private static LogEntry LogEntryFor(Report report, DeviceInfo device, GroupDef group, List<LoggedTask> others) => new()
    {
        Device = device.Name,
        Serial = device.Serial,
        Model = device.Model,
        Group = group.Name,
        GroupAr = group.NameAr,
        Technician = report.Technician,
        Finished = report.Finished,
        Minutes = report.Results.Sum(r => r.Duration.TotalMinutes),
        Report = report.FileName,
        Tasks = report.Results.Select(r => LoggedTask.For(r.Program, r.Outcome)).ToList(),
        Others = others,
    };
}
