using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using UhbTool.App.Services;
using UhbTool.Core;

namespace UhbTool.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    /// <summary>Tells every binding to read again.</summary>
    public void ChangedAll() => PropertyChanged?.Invoke(this, new(null));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed(name);
        return true;
    }
}

public enum Look { Normal, Running, Good, Bad }
public enum Phase { Checking, Review, Preparing, Running, Done }

public sealed class TaskRow(ProgramDef program, MainViewModel owner) : Observable
{
    private bool _selected;
    public ProgramDef Program => program;
    public Inspection? Inspection { get; set; }
    public Msg? Activity { get; set; }
    public TaskResult? Result { get; set; }

    public string Name => program.DisplayName(Loc.Instance.Language);
    public bool Reviewing => owner.Phase is Phase.Checking or Phase.Review or Phase.Preparing;
    public bool IsReady => Inspection?.State == TaskState.Ready;
    public bool CanSelect => IsReady && owner.Phase == Phase.Review;
    public bool Selected { get => _selected; set { if (Set(ref _selected, value && IsReady)) owner.SelectionChanged(); } }

    public string Status => Reviewing
        ? Inspection is null ? Loc.Get("state.checking") : Loc.Get(Inspection.Detail)
        : Result is not null
            ? Result.Outcome == Outcome.Failed && !owner.InDone ? $"{Loc.Get("outcome.Failed")}: {Loc.Get(Result.Detail)}" : Loc.Get(Result.Detail)
            : Loc.Get(Activity ?? new("run.waiting"));

    public Look Look => Reviewing
        ? Inspection?.State is TaskState.MissingFiles or TaskState.Blocked ? Look.Bad : Look.Normal
        : Result?.Outcome switch
        {
            Outcome.Succeeded => Look.Good,
            Outcome.Failed => Look.Bad,
            null when Activity is not null => Look.Running,
            _ => Look.Normal,
        };
}

public sealed record Section(string TitleKey, List<TaskRow> Rows)
{
    public string Title => Loc.Get(TitleKey);
}

public sealed record GroupItem(GroupDef Group)
{
    public string Name => Group.DisplayName(Loc.Instance.Language);
}

public sealed class MainViewModel(AppServices services) : Observable
{
    private readonly AppServices _services = services;
    private List<TaskRow> _rows = [];
    private GroupItem? _group;
    private bool _closeApps;
    private string _technician = services.Settings.Technician;
    private Msg? _notice = services.Store.LoadWarning;
    private RunControl? _control;
    private TaskRow? _current;
    private int _finished, _total, _checkId;
    private Report? _report;
    private List<string> _newFiles = [];

    public Phase Phase { get; private set; } = Phase.Review;
    public List<GroupItem> Groups { get; private set; } = services.Catalog.Groups.Select(g => new GroupItem(g)).ToList();
    public List<Section> Sections { get; private set; } = [];
    public string? ReportPath { get; private set; }
    public bool CloseApps { get => _closeApps; set => Set(ref _closeApps, value); }

    public string Technician { get => _technician; set => Set(ref _technician, value); }

    public GroupItem? Group
    {
        get => _group;
        set { if (value is not null && Set(ref _group, value)) _ = CheckAsync(); }
    }

    /// <summary>Raised when the run moves to another task.</summary>
    public event Action<TaskRow>? Moved;

    public bool Idle => Phase is Phase.Review or Phase.Done;
    public bool InReview => Phase is Phase.Checking or Phase.Review or Phase.Preparing;
    public bool InRun => Phase == Phase.Running;
    public bool InDone => Phase == Phase.Done;
    public bool ShowProgress => InRun || InDone;
    public bool CanStart => Phase == Phase.Review && Selected.Count > 0;
    public bool CanStop => InRun && _control is { StopAfterCurrent: false } or { Abort.IsCancellationRequested: false };
    public bool HasReport => ReportPath is not null;
    public bool CanRestart => InDone && _report!.RestartNeeded;
    public bool HasFailures => InDone && Failed.Count > 0;
    public double Progress => _total == 0 ? 0 : (double)_finished / _total;
    public ProgramDef? Current => _current?.Program;

    public List<ProgramDef> Selected => _rows.Where(r => r.Selected).Select(r => r.Program).ToList();
    public List<ProgramDef> Failed => _report?.Results.Where(r => r.Outcome is Outcome.Failed or Outcome.NotRun).Select(r => r.Program).ToList() ?? [];
    private IEnumerable<TaskRow> Selectable => _rows.Where(r => r.IsReady && !r.Program.Sensitive);
    private bool AllSelected => Selectable.Any() && Selectable.All(r => r.Selected);

    public string Title => InDone ? Loc.Get("done.title") : _group?.Name ?? Loc.Get("app.title");
    public string Subtitle => Phase switch
    {
        Phase.Checking => Loc.Get("review.checking"),
        Phase.Running => $"{Loc.Get("run.progress", Math.Min(_finished + 1, _total), _total)}  {_current?.Name}",
        Phase.Done when _report is { } r => Loc.Get("report.summary", r.Count(Outcome.Succeeded), r.Count(Outcome.Failed), r.Count(Outcome.Skipped), r.Count(Outcome.NotRun)),
        _ when _rows.Count > 0 => Loc.Get("review.counts", _rows.Count(r => r.IsReady), _rows.Count(r => r.Inspection?.State == TaskState.Installed),
            _rows.Count(r => r.Inspection?.State is TaskState.MissingFiles or TaskState.Blocked)),
        _ => "",
    };
    public string Notice
    {
        get
        {
            var lines = new List<string>();
            if (_notice is not null) lines.Add(Loc.Get(_notice));
            if (InReview && _newFiles.Count > 0) lines.Add(Loc.Get("review.newFiles", string.Join(Loc.Instance.Language == "ar" ? "، " : ", ", _newFiles.Take(5)) + (_newFiles.Count > 5 ? " …" : "")));
            if (InDone && _report!.RestartNeeded) lines.Add(Loc.Get("report.restart"));
            if (!InDone && _services.OtherUser is { } other && _rows.Where(r => r.Program.PerUser).Select(r => r.Name).ToList() is { Count: > 0 } affected)
                lines.Add(Loc.Get("account.other", Environment.UserName, other, string.Join(Loc.Instance.Language == "ar" ? "، " : ", ", affected)));
            if (_services.IsDemo) lines.Add(Loc.Get("app.demo"));
            return string.Join("\n", lines);
        }
    }
    public string EmptyText => Groups.Count == 0 ? Loc.Get("review.noGroups") : _group is { Group.Programs.Count: 0 } ? Loc.Get("review.empty") : "";
    public string StartText => Loc.Get("review.start", Selected.Count);
    public string SelectText => Loc.Get(AllSelected ? "review.clear" : "review.selectAll");
    public string RetryText => Loc.Get("done.retry", Failed.Count);
    public string RunNote => _control is { StopAfterCurrent: true } ? Loc.Get("run.stopping") : "";

    public void SelectionChanged()
    {
        Changed(nameof(CanStart)); Changed(nameof(StartText)); Changed(nameof(SelectText));
    }

    public void ToggleAll()
    {
        var select = !AllSelected;
        // Selecting leaves sensitive tasks alone; clearing clears everything.
        foreach (var row in select ? Selectable.ToList() : _rows) row.Selected = select;
    }

    public void Notify(Msg? message) { _notice = message; Changed(nameof(Notice)); }

    /// <summary>Redraws everything, for example after switching language.</summary>
    public void Redraw()
    {
        foreach (var row in _rows) row.ChangedAll();
        var (groups, group) = (Groups, _group);
        Groups = [.. groups.Select(g => g with { })];
        _group = group is null ? null : Groups[groups.IndexOf(group)];
        Sections = [.. Sections.Select(s => s with { })];
        ChangedAll();
    }

    public void ReloadCatalog()
    {
        var id = _group?.Group.Id;
        Groups = _services.Catalog.Groups.Select(g => new GroupItem(g)).ToList();
        _group = Groups.FirstOrDefault(g => g.Group.Id == id) ?? Groups.FirstOrDefault();
        if (_group is not null) { ChangedAll(); _ = CheckAsync(); return; }
        (_rows, Sections, _report, Phase) = ([], [], null, Phase.Review);
        ChangedAll();
    }

    /// <summary>Reads the state of every task in the group, then selects <paramref name="select"/>, or everything ready that is not sensitive. Only the latest check may update the screen.</summary>
    public async Task CheckAsync(IReadOnlySet<string>? select = null)
    {
        if (_group is null) return;
        var id = ++_checkId;
        Phase = Phase.Checking;
        _report = null;
        ReportPath = null;
        var rows = _rows = _services.Catalog.ProgramsOf(_group.Group).Select(p => new TaskRow(p, this)).ToList();
        BuildSections();
        _newFiles = _services.NewFiles();
        ChangedAll();

        // Reading the disk can take half a minute, so the other tasks do not wait for it.
        var disk = rows.Where(r => r.Program.Action == "shrink-disk").ToList();
        await Task.WhenAll(rows.Except(disk).Select(InspectAsync));
        var diskCheck = Task.WhenAll(disk.Select(InspectAsync));
        if (select is not null) await diskCheck; // a retry needs the full picture
        if (id != _checkId) return;

        Phase = Phase.Review;
        foreach (var row in rows) { row.Selected = select?.Contains(row.Program.Id) ?? !row.Program.Sensitive; row.ChangedAll(); }
        ChangedAll();
        await diskCheck;
        if (id == _checkId && InReview) ChangedAll();

        async Task InspectAsync(TaskRow row)
        {
            row.Inspection = await Task.Run(() =>
            {
                try { return _services.Inspector.Inspect(row.Program); }
                catch (Exception e) { return new Inspection(TaskState.Blocked, new("result.error", e.Message)); }
            });
            row.ChangedAll();
        }
    }

    private void BuildSections()
    {
        Section Make(string key, Func<ProgramDef, bool> match) => new(key, _rows.Where(r => match(r.Program)).ToList());
        Sections = new[]
        {
            Make("section.interactive", p => p is { Interactive: true, Sensitive: false }),
            Make("section.automatic", p => p is { Interactive: false, Sensitive: false }),
            Make("section.sensitive", p => p.Sensitive),
        }.Where(s => s.Rows.Count > 0).ToList();
    }

    public void SetPreparing(bool on)
    {
        Phase = on ? Phase.Preparing : Phase.Review;
        foreach (var row in _rows) row.ChangedAll();
        ChangedAll();
    }

    public async Task RunAsync(List<ProgramDef> programs, RunInputs inputs)
    {
        var ordered = RunEngine.Order(programs);
        _rows = ordered.Select(p => new TaskRow(p, this)).ToList();
        (_finished, _total, _current, _report, ReportPath, _notice) = (0, ordered.Count, null, null, null, null);
        _control = new();
        Phase = Phase.Running;
        BuildSections();
        ChangedAll();

        Desktop.KeepAwake(true);
        try
        {
            var progress = new Progress<RunEvent>(OnEvent);
            var control = _control;
            var results = await Task.Run(() => _services.Engine.RunAsync(ordered, inputs, ((IProgress<RunEvent>)progress).Report, control));

            // Results are the truth; progress events may still be queued.
            for (var i = 0; i < _rows.Count; i++) _rows[i].Result = results[i];
            _services.Learn(results);
            _finished = _total;
            var device = await _services.DeviceAsync();
            var technician = Technician.Trim();
            _report = new(device.Name, _group!.Name, DateTime.Now, results) { Serial = device.Serial, Technician = technician };
            Phase = Phase.Done;
            // What needs attention comes first.
            Sections = new[] { Outcome.Failed, Outcome.NotRun, Outcome.Succeeded, Outcome.Skipped }
                .Select(o => new Section("outcome." + o, _rows.Where(r => r.Result!.Outcome == o).ToList()))
                .Where(s => s.Rows.Count > 0).ToList();
            try { ReportPath = _report.Save(_services.ReportsFolder, Loc.Instance.Language); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _notice = new("done.reportFailed", e.Message); }
            if (_services.Record(_report, device, _group.Group) is { } problem) _notice ??= problem;
        }
        finally
        {
            Desktop.KeepAwake(false);
        }
        foreach (var row in _rows) row.ChangedAll();
        ChangedAll();
    }

    private void OnEvent(RunEvent e)
    {
        if (Phase != Phase.Running) return;
        var row = _rows[e.Index];
        row.Activity = e.Activity;
        row.Result = e.Result;
        row.ChangedAll();
        var moved = e.Result is null && _current != row;
        if (e.Result is null) _current = row; else _finished = e.Index + 1;
        ChangedAll();
        if (moved) Moved?.Invoke(row);
    }

    public void Stop(bool now)
    {
        if (now) _control?.StopNow(); else _control?.Stop();
        ChangedAll();
    }
}
