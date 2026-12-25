using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using UhbTool.App.Services;
using UhbTool.Core;

namespace UhbTool.App;

public sealed class ProgramEdit(ProgramDef source) : Observable
{
    private string _name = source.Name, _nameAr = source.NameAr, _file = source.Steps.FirstOrDefault()?.File ?? "",
        _arguments = source.Steps.FirstOrDefault()?.Arguments ?? "", _verify = string.Join(Environment.NewLine, source.Verify);
    private bool _interactive = source.Interactive;

    public string Id => source.Id;
    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public string File { get => _file; set => Set(ref _file, value); }
    public string Arguments { get => _arguments; set => Set(ref _arguments, value); }
    public string Verify { get => _verify; set => Set(ref _verify, value); }
    public string Timeout { get; set; } = source.TimeoutMinutes.ToString();
    public bool Interactive { get => _interactive; set => Set(ref _interactive, value); }

    /// <summary>What detection or a trial found out, shown under the options.</summary>
    public string Finding { get; private set; } = "";
    public string Suggestion { get; private set; } = "";
    public bool HasFinding => Finding != "";
    public bool HasSuggestion => Suggestion != "";

    public void Show(string finding, string suggestion = "")
    {
        (Finding, Suggestion) = (finding, suggestion);
        Changed(nameof(Finding)); Changed(nameof(Suggestion)); Changed(nameof(HasFinding)); Changed(nameof(HasSuggestion));
    }

    /// <summary>Fills in what is empty and only suggests where something was typed.</summary>
    public void Apply(Detection found)
    {
        if (found.Arguments == "" && found.Certainty == Certainty.Unknown && Arguments.Trim() == "") Interactive = true; // it will open a window
        if (Verify.Trim() == "" && found.Verify is { } verify) Verify = verify;
        if (found.ProductName is { Length: > 0 } product && Name == Loc.Get("editor.newProgram")) Name = product;

        if (found.Certainty == Certainty.Unknown) { Show(Loc.Get("detect.unknown")); return; }
        if (found.Interactive) { Interactive = true; Show(Loc.Get("detect.interactive", found.Type)); return; }

        var current = Arguments.Trim();
        if (current != "" && current != found.Arguments) { Show(Loc.Get("detect.differs", found.Type), found.Arguments); return; }
        Arguments = found.Arguments;
        Show(found switch
        {
            { Arguments: "" } => Loc.Get("detect.noOptions", found.Type),
            { Certainty: Certainty.Guess } => Loc.Get("detect.guess", found.Type),
            _ => Loc.Get(current == "" ? "detect.filled" : "detect.same", found.Type),
        });
    }
    /// <summary>One entry per group, shared with the group's own list.</summary>
    public ObservableCollection<Member> Memberships { get; } = [];
    public bool Sensitive { get; set; } = source.Sensitive;

    public string Label => Text.PickName(Name, NameAr, Loc.Instance.Language);
    public bool IsInstaller => source.Action is null;
    /// <summary>One plain file with options; anything richer is kept untouched.</summary>
    public bool IsSimple => IsInstaller && source.Steps is [{ WingetId: null, ExtractTo: null }];
    public bool HasNote => !IsSimple;
    public string Note => Loc.Get(IsInstaller ? "editor.multiStep" : "editor.builtIn");
    public bool TimeoutIsValid => int.TryParse(Timeout, out var minutes) && minutes is >= 1 and <= 600;

    public ProgramDef ToProgram() => source with
    {
        Name = Name.Trim(), NameAr = NameAr.Trim(), Interactive = Interactive, Sensitive = Sensitive,
        TimeoutMinutes = int.TryParse(Timeout, out var minutes) ? minutes : source.TimeoutMinutes,
        Steps = IsSimple ? [source.Steps[0] with { File = File.Trim(), Arguments = Arguments.Trim() }] : source.Steps,
        Verify = Verify.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(),
    };
}

public sealed class Member : Observable
{
    private bool _included;
    public Member(ProgramEdit program, GroupEdit group, bool included)
    {
        (Program, Group, _included) = (program, group, included);
        program.Memberships.Add(this);
    }

    public ProgramEdit Program { get; }
    public GroupEdit Group { get; }
    public bool Included { get => _included; set => Set(ref _included, value); }
}

public sealed class GroupEdit : Observable
{
    private readonly GroupDef _source;
    public string Id => _source.Id;
    private string _name, _nameAr;

    public GroupEdit(GroupDef source, IEnumerable<ProgramEdit> programs)
    {
        (_source, _name, _nameAr) = (source, source.Name, source.NameAr);
        // Members first, in the group's own order, so saving does not reorder tasks.
        Members = new(programs.Select(p => new Member(p, this, source.Programs.Contains(p.Id)))
            .OrderBy(m => m.Included ? source.Programs.IndexOf(m.Program.Id) : int.MaxValue));
    }

    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public ObservableCollection<Member> Members { get; }
    public string Label => Text.PickName(Name, NameAr, Loc.Instance.Language);

    public GroupDef ToGroup() => _source with { Name = Name.Trim(), NameAr = NameAr.Trim(), Programs = Members.Where(m => m.Included).Select(m => m.Program.Id).ToList() };
}

public partial class Editor : Window
{
    private readonly AppServices _services;
    private readonly ObservableCollection<ProgramEdit> _programs;
    private readonly ObservableCollection<GroupEdit> _groups;
    private readonly string _before;
    private readonly string? _currentGroup;
    private bool _closeApproved;

    /// <param name="currentGroup">New programs join this group.</param>
    public Editor(AppServices services, string? currentGroup = null)
    {
        _services = services;
        _currentGroup = currentGroup;
        _programs = new(services.Catalog.Programs.Select(p => new ProgramEdit(p)));
        _groups = new(services.Catalog.Groups.Select(g => new GroupEdit(g, _programs)));
        InitializeComponent();
        _before = Snapshot();
        ShowTab();
    }

    private bool OnPrograms => ProgramsTab.IsChecked == true;
    private Catalog Build() => new() { Programs = _programs.Select(p => p.ToProgram()).ToList(), Groups = _groups.Select(g => g.ToGroup()).ToList() };
    private string Snapshot() => JsonSerializer.Serialize(Build(), Json.Options);

    private void Tab_Checked(object sender, RoutedEventArgs e) { if (IsInitialized) ShowTab(); }

    private void ShowTab()
    {
        List.ItemsSource = OnPrograms ? _programs : _groups;
        AddButton.Content = Loc.Get(OnPrograms ? "editor.addProgram" : "editor.addGroup");
        List.SelectedIndex = 0;
        ShowNewFiles();
    }

    private List<string> NewFiles() => _services.NewFiles(Build().Programs.SelectMany(p => p.Steps).Select(s => s.File));

    private void ShowNewFiles()
    {
        var count = OnPrograms ? NewFiles().Count : 0;
        AddNewButton.Content = Loc.Get("editor.addNew", count);
        AddNewButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private ProgramEdit AddProgram(string file = "")
    {
        var program = new ProgramEdit(new() { Id = Guid.NewGuid().ToString("N")[..8], Name = Loc.Get("editor.newProgram"), Steps = [new() { File = file }] });
        _programs.Add(program);
        foreach (var group in _groups) group.Members.Add(new(program, group, group.Id == _currentGroup));
        return program;
    }

    /// <summary>Adds every installer in setupFiles that no program uses yet.</summary>
    public async Task AddNewFilesAsync()
    {
        IsEnabled = false;
        try
        {
            var added = new List<ProgramEdit>();
            foreach (var file in NewFiles())
            {
                var program = AddProgram(SetupFiles.PatternFor(_services.SetupFolder, file));
                await DetectAsync(program);
                if (program.Name == Loc.Get("editor.newProgram")) program.Name = SetupFiles.NameFrom(file);
                added.Add(program);
            }
            if (added.Count == 0) return;
            List.SelectedItem = added[0];
            List.ScrollIntoView(added[0]);
            Problem.Text = "";
            AddedNote.Text = Loc.Get("editor.added", added.Count);
        }
        finally { IsEnabled = true; ShowNewFiles(); }
    }

    private async void AddNew_Click(object sender, RoutedEventArgs e) => await AddNewFilesAsync();

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Form.Content = List.SelectedItem;
        DeleteButton.IsEnabled = List.SelectedItem is GroupEdit or ProgramEdit { IsInstaller: true }; // built-in tasks can only leave a group
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (OnPrograms) List.SelectedItem = AddProgram();
        else
        {
            var group = new GroupEdit(new() { Id = Guid.NewGuid().ToString("N")[..8], Name = Loc.Get("editor.newGroup") }, _programs);
            _groups.Add(group);
            List.SelectedItem = group;
        }
        List.ScrollIntoView(List.SelectedItem);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var index = List.SelectedIndex;
        if (List.SelectedItem is ProgramEdit program)
        {
            _programs.Remove(program);
            foreach (var group in _groups)
                if (group.Members.FirstOrDefault(m => m.Program == program) is { } member) group.Members.Remove(member);
        }
        else if (List.SelectedItem is GroupEdit group)
        {
            _groups.Remove(group);
            foreach (var member in group.Members) member.Program.Memberships.Remove(member);
        }
        List.SelectedIndex = Math.Min(index, List.Items.Count - 1);
        ShowNewFiles();
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Form.Content is not ProgramEdit program) return;
        AddedNote.Text = "";
        var folder = _services.SetupFolder;
        Directory.CreateDirectory(folder);
        var picker = new OpenFileDialog { Filter = $"{PickerTypes}|{PickerTypes}", InitialDirectory = folder };
        if (picker.ShowDialog(this) != true) return;

        // Already inside setupFiles (perhaps in a subfolder): just refer to it.
        var relative = Path.GetRelativePath(folder, picker.FileName);
        if (!relative.StartsWith("..") && !Path.IsPathRooted(relative)) 
        {
            program.File = relative.Contains('\\') ? relative : SetupFiles.PatternFor(folder, relative);
            await DetectAsync(program);
            ShowNewFiles();
            return;
        }

        var name = Path.GetFileName(picker.FileName);
        var target = Path.Combine(folder, name);
        if (File.Exists(target)) { Problem.Text = Loc.Get("editor.fileExists", name); return; }
        IsEnabled = false;
        try
        {
            // Installers can be gigabytes, so copy in the background and rename once complete.
            await Task.Run(() => { File.Copy(picker.FileName, target + ".part", overwrite: true); File.Move(target + ".part", target); });
            program.File = SetupFiles.PatternFor(folder, name);
            Problem.Text = "";
            await DetectAsync(program);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Problem.Text = Loc.Get("editor.copyFailed", error.Message); }
        finally { IsEnabled = true; }
    }

    // Zip is left out: it also needs a destination folder.
    private static readonly string PickerTypes = string.Join(";", CommandBuilder.Supported.Where(t => t != ".zip").Select(t => "*" + t));

    private string? FileOf(ProgramEdit program)
    {
        var path = _services.Inspector.FullPath(program.File.Trim());
        if (File.Exists(path)) return path;
        program.Show(Loc.Get("detect.noFile", program.File));
        return null;
    }

    private async Task DetectAsync(ProgramEdit program)
    {
        if (FileOf(program) is not { } path) return;
        try { program.Apply(await Task.Run(() =>
            {
                var found = InstallerDetector.Detect(path);
                return found.ProductName is null && path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ? found with { ProductName = MsiInfo.ProductName(path) } : found;
            })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException) { program.Show(Loc.Get("detect.failed", e.Message)); }
    }

    private async void Detect_Click(object sender, RoutedEventArgs e) { if (Form.Content is ProgramEdit program) await DetectAsync(program); }

    private void UseSuggestion_Click(object sender, RoutedEventArgs e)
    {
        if (Form.Content is not ProgramEdit program) return;
        program.Arguments = program.Suggestion;
        program.Show("");
    }

    private void Common_Click(object sender, RoutedEventArgs e)
    {
        if (Form.Content is not ProgramEdit program) return;
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, FlowDirection = FlowDirection.LeftToRight, MaxHeight = 420 };
        foreach (var (type, arguments) in InstallerDetector.CommonOptions)
        {
            // TextBlocks, because a plain header would treat "_" as a shortcut key.
            var item = new MenuItem { Header = new TextBlock { Text = arguments }, InputGestureText = type };
            item.Click += (_, _) => program.Arguments = arguments;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Trial_Click(object sender, RoutedEventArgs e)
    {
        if (Form.Content is not ProgramEdit program || FileOf(program) is not { } path) return;
        if (Dialog.Ask(this, Loc.Get("trial.title"), Loc.Get("trial.body", program.Label), null, Loc.Get("trial.start"), Loc.Get("dialog.cancel")) != 0) return;

        var trial = new InstallTrial(CommandBuilder.Build(new() { File = program.File.Trim(), Arguments = program.Arguments.Trim() }, path), program.Name, _services.IsDemo);
        var result = Dialog.While(this, Loc.Get("trial.running"), program.Label, Loc.Get("trial.stop"), trial.RunAsync);
        program.Show(Describe(program, result));
    }

    private static string Describe(ProgramEdit program, TrialResult result)
    {
        if (result.Stopped) return Loc.Get("trial.stopped");
        if (result.Error is { } error) return Loc.Get("result.error", error);
        var lines = new List<string>
        {
            result.ExitCode is not (0 or 3010 or 1641) ? Loc.Get("trial.code", result.ExitCode)
            : result.Window is { } window ? Loc.Get("trial.window", window) : Loc.Get("trial.silent"),
        };
        if (result.InstallPath is not { } path) lines.Add(Loc.Get("trial.noPath"));
        else if (program.Verify.Trim() == "") { program.Verify = path; lines.Add(Loc.Get("trial.path")); }
        else lines.Add(Loc.Get("trial.foundPath", path));
        return string.Join("\n", lines);
    }

    private void Password_Click(object sender, RoutedEventArgs e) => MainWindow.SetPassword(this, _services);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        AddedNote.Text = ""; // the same place shows what is wrong
        if (_programs.FirstOrDefault(p => !p.TimeoutIsValid) is { } bad) { Problem.Text = Loc.Get("editor.badTimeout", bad.Label); return; }
        var catalog = Build();
        if (catalog.Validate() is { } problem) { Problem.Text = Loc.Get(problem); return; }
        try { _services.Store.Save(catalog); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Problem.Text = Loc.Get("editor.saveFailed", error.Message); return; }
        _services.Catalog = catalog;
        _closeApproved = true;
        DialogResult = true;
    }

    /// <summary>For automated runs, where nobody can answer the question about unsaved changes.</summary>
    public void Discard() { _closeApproved = true; Close(); }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsEnabled) e.Cancel = true; // a file is still being copied
        else if (!_closeApproved && Snapshot() != _before)
            e.Cancel = Dialog.Ask(this, Title, Loc.Get("editor.discard"), null, Loc.Get("editor.keep"), Loc.Get("editor.discardYes")) != 1;
        base.OnClosing(e);
    }
}
