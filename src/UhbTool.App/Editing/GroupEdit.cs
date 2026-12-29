using System.Collections.ObjectModel;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>A group while it is being edited.</summary>
public sealed class GroupEdit : Observable
{
    private readonly GroupDef _source;
    private string _name, _nameAr;

    public GroupEdit(GroupDef source, IEnumerable<ProgramEdit> programs)
    {
        (_source, _name, _nameAr) = (source, source.Name, source.NameAr);
        // Members first, in the group's own order, so saving does not reorder tasks.
        Members = new(programs
            .Select(p => new Member(p, this, source.Programs.Contains(p.Id)))
            .OrderBy(m => m.Included ? source.Programs.IndexOf(m.Program.Id) : int.MaxValue));
    }

    public string Id => _source.Id;
    public string Name { get => _name; set { if (Set(ref _name, value)) Changed(nameof(Label)); } }
    public string NameAr { get => _nameAr; set { if (Set(ref _nameAr, value)) Changed(nameof(Label)); } }
    public string Label => Text.PickName(Name, NameAr, Loc.Instance.Language);
    public ObservableCollection<Member> Members { get; }

    public GroupDef ToGroup() => _source with
    {
        Name = Name.Trim(),
        NameAr = NameAr.Trim(),
        Programs = Members.Where(m => m.Included).Select(m => m.Program.Id).ToList(),
    };
}

/// <summary>Whether one program is in one group. Shown on both forms.</summary>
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
