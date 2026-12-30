using UhbTool.Core;

namespace UhbTool.App;

public enum Look { Normal, Running, Good, Bad }

/// <summary>One task on the main screen: its state before a run, then its progress and result.</summary>
public sealed class TaskRow(ProgramDef program, MainViewModel owner) : Observable
{
    private bool _selected;

    public ProgramDef Program => program;
    public Inspection? Inspection { get; set; }
    public Msg? Activity { get; set; }
    public TaskResult? Result { get; set; }

    public string Name => program.DisplayName(Loc.Instance.Language);
    public bool Reviewing => owner.InReview;
    public bool IsReady => Inspection?.State == TaskState.Ready;
    public bool IsInstalled => Inspection?.State == TaskState.Installed;
    public bool IsUnavailable => Inspection?.State is TaskState.MissingFiles or TaskState.Blocked;
    public bool CanSelect => IsReady && owner.Phase == Phase.Review;

    public bool Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value && IsReady)) owner.SelectionChanged(); }
    }

    public string Status
    {
        get
        {
            if (Reviewing) return Loc.Get(Inspection?.Detail ?? new("state.checking"));
            if (Result is null) return Loc.Get(Activity ?? new("run.waiting"));
            // At the end, the heading above the row already says that it failed.
            var needsLabel = Result.Outcome == Outcome.Failed && !owner.InDone;
            return needsLabel ? $"{Loc.Get("outcome.Failed")}: {Loc.Get(Result.Detail)}" : Loc.Get(Result.Detail);
        }
    }

    public Look Look
    {
        get
        {
            if (Reviewing) return IsUnavailable ? Look.Bad : Look.Normal;
            return Result?.Outcome switch
            {
                Outcome.Succeeded => Look.Good,
                Outcome.Failed => Look.Bad,
                null when Activity is not null => Look.Running,
                _ => Look.Normal,
            };
        }
    }
}

public sealed record Section(string TitleKey, List<TaskRow> Rows)
{
    public string Title => Loc.Get(TitleKey);
}

public sealed record GroupItem(GroupDef Group)
{
    public string Name => Group.DisplayName(Loc.Instance.Language);
}
