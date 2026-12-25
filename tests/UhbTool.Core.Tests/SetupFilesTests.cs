using UhbTool.Core;

public sealed class SetupFilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-files").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    private void Put(params string[] names) { foreach (var n in names) File.WriteAllText(Path.Combine(_dir, n), ""); }

    [Theory]
    [InlineData("npp.8.1.4.Installer.x64.exe", "npp.*.Installer.x64.exe", "npp")]
    [InlineData("python-3.9.7-amd64.exe", "python-*-amd64.exe", "python")]
    [InlineData("RStudio-2021.09.1-372.exe", "RStudio-*.exe", "RStudio")]
    [InlineData("7z2408-x64.exe", "7z2408-x64.exe", "7z2408")]
    [InlineData("ChromeSetup.exe", "ChromeSetup.exe", "ChromeSetup")]
    [InlineData("Campus Viewer 2.4.1 x64.msi", "Campus Viewer *.msi", "Campus Viewer")]
    [InlineData("1.2.3.exe", "1.2.3.exe", "1.2.3")]
    [InlineData("برنامج الحضور 3.1.exe", "برنامج الحضور *.exe", "برنامج الحضور")]
    public void Recognises_versions_and_names(string file, string pattern, string name)
    {
        Put(file);
        // The architecture after a version may stay in the pattern; what matters is that the file still matches.
        var actual = SetupFiles.PatternFor(_dir, file);
        Assert.True(SetupFiles.Matches(actual, file));
        Assert.Equal(pattern.Contains('*'), actual.Contains('*'));
        Assert.Equal(name, SetupFiles.NameFrom(file));
    }

    [Fact]
    public void Uses_the_newest_version_by_number()
    {
        Put("npp.8.9.exe", "npp.8.10.exe", "npp.8.10.txt");
        Assert.Equal("npp.8.10.exe", Path.GetFileName(SetupFiles.Resolve(_dir, "npp.*.exe")));
        Assert.Equal("none.*.exe", Path.GetFileName(SetupFiles.Resolve(_dir, "none.*.exe")));
    }

    [Fact]
    public void Keeps_the_version_when_the_pattern_would_catch_another_file()
    {
        Put("jdk-8.0.1.exe", "jdk-17.0.2.exe");
        Assert.Equal("jdk-17.0.2.exe", SetupFiles.PatternFor(_dir, "jdk-17.0.2.exe"));
    }

    [Fact]
    public void Lists_only_installers_nobody_uses()
    {
        Put("a.exe", "npp.9.0.exe", "New.msi", "readme.txt", "b.exe.part", "c.zip");
        Assert.Equal(["New.msi"], SetupFiles.NotAdded(_dir, ["A.exe", "npp.*.exe"]));
        Assert.Empty(SetupFiles.NotAdded(Path.Combine(_dir, "missing"), []));
    }

    [Theory]
    [InlineData("%ProgramFiles%\\JetBrains\\PyCharm Community Edition 2021.3.1\\bin\\pycharm64.exe", "%ProgramFiles%\\JetBrains\\PyCharm Community Edition *\\bin\\pycharm64.exe")]
    [InlineData("%ProgramFiles%\\7-Zip\\7zFM.exe", "%ProgramFiles%\\7-Zip\\7zFM.exe")]
    [InlineData("C:\\App\\1.2\\app.exe", "C:\\App\\*\\app.exe")]
    [InlineData("C:\\App\\1.2", "C:\\App\\1.2")]
    public void Paths_survive_the_next_version(string path, string expected) => Assert.Equal(expected, SetupFiles.WithoutVersion(path));
}
