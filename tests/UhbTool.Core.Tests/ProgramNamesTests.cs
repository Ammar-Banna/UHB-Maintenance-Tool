using UhbTool.Core;

public class ProgramNamesTests
{
    private const string VisualC = "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810";

    private static (string Name, bool IsCertain)? Choose(string hint, params string[] added) =>
        ProgramNames.Choose(added.Select(name => new RegisteredProgram(name, name)), hint) is var (program, isCertain) ? (program.Name, isCertain) : null;

    [Fact]
    public void Prefers_the_program_that_shares_a_name()
    {
        Assert.Equal(("iTunes", true), Choose("iTunes64Setup", "Bonjour", "Apple Software Update", "iTunes"));
        Assert.Equal(("Google Drive", true), Choose("Google Drive", "Google Chrome", "Google Drive"));
    }

    [Fact]
    public void Never_takes_a_component_for_the_program()
    {
        Assert.Null(Choose("Campus App", VisualC));
        Assert.Equal(("Attendance 3", false), Choose("Campus App", VisualC, "Attendance 3"));
        Assert.Equal((VisualC, true), Choose("Microsoft Visual C++ Redistributable", VisualC));
    }

    [Fact]
    public void Does_not_guess_between_two_strangers() => Assert.Null(Choose("Campus App", "One", "Two"));

    [Fact]
    public void A_program_file_is_better_proof_than_a_folder()
    {
        RegisteredProgram[] added = [new("1", "Campus Helper", Folder: "f"), new("2", "Campus App", File: "a.exe")];
        Assert.Equal("2", ProgramNames.Choose(added, "Campus")!.Value.Program.Key);
    }

    [Fact]
    public void The_hint_also_uses_the_file_name()
    {
        ProgramDef program = new() { Name = "برنامج الحضور", Steps = [new() { File = "Attendance-*.exe" }] };
        Assert.True(ProgramNames.AreRelated("Attendance 3", ProgramNames.HintFor(program)));
    }
}
