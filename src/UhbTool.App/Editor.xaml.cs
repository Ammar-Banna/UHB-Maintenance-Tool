using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

public sealed class ProgramEdit(ProgramDef source) : Observable
{
    private string _name = source.Name, _nameAr = source.NameAr, _file = source.Steps.FirstOrDefault()?.File ?? "";

    public string Id => source.Id;
    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public string File { get => _file; set => Set(ref _file, value); }
    public string Arguments { get; set; } = source.Steps.FirstOrDefault()?.Arguments ?? "";
    public string Verify { get; set; } = string.Join(Environment.NewLine, source.Verify);
    public string Timeout { get; set; } = source.TimeoutMinutes.ToString();
    public bool Interactive { get; set; } = source.Interactive;
    public bool Sensitive { get; set; } = source.Sensitive;

    public string Label => Loc.Instance.Language == "ar" && NameAr != "" ? NameAr : Name;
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

public sealed class Member(ProgramEdit program, bool included)
{
    public ProgramEdit Program => program;
    public bool Included { get; set; } = included;
}

public sealed class GroupEdit : Observable
{
    private readonly GroupDef _source;
    private string _name, _nameAr;

    public GroupEdit(GroupDef source, IEnumerable<ProgramEdit> programs)
    {
        (_source, _name, _nameAr) = (source, source.Name, source.NameAr);
        // Members first, in the group's own order, so saving does not reorder tasks.
        Members = new(programs.Select(p => new Member(p, source.Programs.Contains(p.Id)))
            .OrderBy(m => m.Included ? source.Programs.IndexOf(m.Program.Id) : int.MaxValue));
    }

    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public ObservableCollection<Member> Members { get; }
    public string Label => Loc.Instance.Language == "ar" && NameAr != "" ? NameAr : Name;

    public GroupDef ToGroup() => _source with { Name = Name.Trim(), NameAr = NameAr.Trim(), Programs = Members.Where(m => m.Included).Select(m => m.Program.Id).ToList() };
}

public partial class Editor : Window
{
    private readonly AppServices _services;
    private readonly ObservableCollection<ProgramEdit> _programs;
    private readonly ObservableCollection<GroupEdit> _groups;
    private readonly string _before;
    private bool _closeApproved;

    public Editor(AppServices services)
    {
        _services = services;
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
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Form.Content = List.SelectedItem;
        DeleteButton.IsEnabled = List.SelectedItem is GroupEdit or ProgramEdit { IsInstaller: true }; // built-in tasks can only leave a group
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        if (OnPrograms)
        {
            var program = new ProgramEdit(new() { Id = id, Name = Loc.Get("editor.newProgram"), Steps = [new()] });
            _programs.Add(program);
            foreach (var group in _groups) group.Members.Add(new(program, false));
            List.SelectedItem = program;
        }
        else
        {
            var group = new GroupEdit(new() { Id = id, Name = Loc.Get("editor.newGroup") }, _programs);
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
        else if (List.SelectedItem is GroupEdit group) _groups.Remove(group);
        List.SelectedIndex = Math.Min(index, List.Items.Count - 1);
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Form.Content is not ProgramEdit program) return;
        var folder = _services.SetupFolder;
        Directory.CreateDirectory(folder);
        var picker = new OpenFileDialog { Filter = "*.exe;*.msi;*.ps1|*.exe;*.msi;*.ps1", InitialDirectory = folder };
        if (picker.ShowDialog(this) != true) return;

        // Already inside setupFiles (perhaps in a subfolder): just refer to it.
        var relative = Path.GetRelativePath(folder, picker.FileName);
        if (!relative.StartsWith("..") && !Path.IsPathRooted(relative)) { program.File = relative; return; }

        var name = Path.GetFileName(picker.FileName);
        var target = Path.Combine(folder, name);
        if (File.Exists(target)) { Problem.Text = Loc.Get("editor.fileExists", name); return; }
        IsEnabled = false;
        try
        {
            // Installers can be gigabytes, so copy in the background and rename once complete.
            await Task.Run(() => { File.Copy(picker.FileName, target + ".part", overwrite: true); File.Move(target + ".part", target); });
            program.File = name;
            Problem.Text = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Problem.Text = Loc.Get("editor.copyFailed", error.Message); }
        finally { IsEnabled = true; }
    }

    private void Password_Click(object sender, RoutedEventArgs e) => MainWindow.SetPassword(this, _services);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_programs.FirstOrDefault(p => !p.TimeoutIsValid) is { } bad) { Problem.Text = Loc.Get("editor.badTimeout", bad.Label); return; }
        var catalog = Build();
        if (catalog.Validate() is { } problem) { Problem.Text = Loc.Get(problem); return; }
        try { _services.Store.Save(catalog); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Problem.Text = Loc.Get("editor.saveFailed", error.Message); return; }
        _services.Catalog = catalog;
        _closeApproved = true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsEnabled) e.Cancel = true; // a file is still being copied
        else if (!_closeApproved && Snapshot() != _before)
            e.Cancel = Dialog.Ask(this, Title, Loc.Get("editor.discard"), null, Loc.Get("editor.keep"), Loc.Get("editor.discardYes")) != 1;
        base.OnClosing(e);
    }
}
