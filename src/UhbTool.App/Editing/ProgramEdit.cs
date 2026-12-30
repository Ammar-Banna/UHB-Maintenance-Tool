using System.Collections.ObjectModel;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>A program while it is being edited.</summary>
public sealed class ProgramEdit(ProgramDef source) : Observable
{
    private string _name = source.Name;
    private string _nameAr = source.NameAr;
    private string _file = source.Steps.FirstOrDefault()?.File ?? "";
    private string _arguments = source.Steps.FirstOrDefault()?.Arguments ?? "";
    private string _verify = string.Join(Environment.NewLine, source.Verify);
    private bool _interactive = source.Interactive;

    // ---- Fields ----

    public string Id => source.Id;
    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public string File { get => _file; set => Set(ref _file, value); }
    public string Arguments { get => _arguments; set => Set(ref _arguments, value); }
    public string Verify { get => _verify; set => Set(ref _verify, value); }
    public bool Interactive { get => _interactive; set => Set(ref _interactive, value); }
    public bool Sensitive { get; set; } = source.Sensitive;
    public string Timeout { get; set; } = source.TimeoutMinutes.ToString();

    /// <summary>One entry per group, shared with the group's own list.</summary>
    public ObservableCollection<Member> Memberships { get; } = [];

    // ---- What the form shows ----

    public string Label => Text.PickName(Name, NameAr, Loc.Instance.Language);
    public bool IsInstaller => source.Action is null;

    /// <summary>One plain file with options; anything richer is kept untouched.</summary>
    public bool IsSimple => IsInstaller && source.Steps is [{ WingetId: null, ExtractTo: null }];

    public bool HasNote => !IsSimple;
    public string Note => Loc.Get(IsInstaller ? "editor.multiStep" : "editor.builtIn");

    /// <summary>What detection or a trial found out, shown under the options.</summary>
    public string Finding { get; private set; } = "";
    public string Suggestion { get; private set; } = "";
    public bool HasFinding => Finding != "";
    public bool HasSuggestion => Suggestion != "";

    // A time limit that was not touched is kept, even one that was written by hand.
    public bool TimeoutIsValid => Timeout == source.TimeoutMinutes.ToString()
        || (int.TryParse(Timeout, out var minutes) && minutes is >= ProgramDef.MinTimeout and <= ProgramDef.MaxTimeout);

    public void Show(string finding, string suggestion = "")
    {
        (Finding, Suggestion) = (finding, suggestion);
        Changed(nameof(Finding));
        Changed(nameof(HasFinding));
        Changed(nameof(Suggestion));
        Changed(nameof(HasSuggestion));
    }

    /// <summary>Fills in what is empty and only suggests where something was typed.</summary>
    public void Apply(Detection found)
    {
        var typed = Arguments.Trim();
        if (Verify.Trim() == "" && found.Verify is { } verify) Verify = verify;
        if (Name == Loc.Get("editor.newProgram") && found.ProductName is { Length: > 0 } product) Name = product;

        if (found.Certainty == Certainty.Unknown)
        {
            if (typed == "") Interactive = true; // it will open a window
            Show(Loc.Get("detect.unknown"));
        }
        else if (found.Interactive)
        {
            Interactive = true;
            Show(Loc.Get("detect.interactive", found.Type));
        }
        else if (typed != "" && typed != found.Arguments)
        {
            Show(Loc.Get("detect.differs", found.Type), found.Arguments);
        }
        else
        {
            Arguments = found.Arguments;
            Show(Loc.Get(found switch
            {
                { Arguments: "" } => "detect.noOptions",
                { Certainty: Certainty.Guess } => "detect.guess",
                _ => typed == "" ? "detect.filled" : "detect.same",
            }, found.Type));
        }
    }

    /// <summary>Shows how a trial went, and fills in the verification path when there is none.</summary>
    public void Apply(TrialResult result)
    {
        Show(result.End switch
        {
            TrialEnd.Stopped => Loc.Get("trial.stopped"),
            TrialEnd.TimedOut => Loc.Get("trial.timeout", InstallTrial.Limit.TotalMinutes),
            TrialEnd.Error => Loc.Get("result.error", result.Error!),
            _ => DescribeInstall(result) + "\n" + TakePath(result.VerifyPath),
        });
    }

    public ProgramDef ToProgram() => source with
    {
        Name = Name.Trim(),
        NameAr = NameAr.Trim(),
        Interactive = Interactive,
        Sensitive = Sensitive,
        TimeoutMinutes = int.TryParse(Timeout, out var minutes) ? minutes : source.TimeoutMinutes,
        Steps = IsSimple ? [source.Steps[0] with { File = File.Trim(), Arguments = Arguments.Trim() }] : source.Steps,
        Verify = Verify.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(),
    };

    private static string DescribeInstall(TrialResult result)
    {
        if (ExitCode.Meaning(result.ExitCode) is not (ExitMeaning.Success or ExitMeaning.RestartNeeded))
            return Loc.Get("trial.code", result.ExitCode);
        return result.Window is { } window ? Loc.Get("trial.window", window) : Loc.Get("trial.silent");
    }

    private string TakePath(string? path)
    {
        if (path is null) return Loc.Get("trial.noPath");
        if (Verify.Trim() != "") return Loc.Get("trial.foundPath", path);
        Verify = path;
        return Loc.Get("trial.path");
    }
}
