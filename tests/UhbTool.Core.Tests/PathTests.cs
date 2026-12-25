using UhbTool.Core;

public sealed class PathTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-path").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void An_empty_folder_left_by_a_failed_setup_proves_nothing()
    {
        var app = Directory.CreateDirectory(Path.Combine(_dir, "App", "bin")).Parent!.FullName;
        Assert.False(PathProbe.Exists(app));
        File.WriteAllText(Path.Combine(app, "bin", "app.exe"), "");
        Assert.True(PathProbe.Exists(app));
        Assert.True(PathProbe.Exists(app + "\\bin\\app.exe"));
        Assert.False(PathProbe.Exists(app + "\\bin\\other.exe"));
    }

    [Fact]
    public void A_star_matches_part_of_one_name()
    {
        foreach (var version in new[] { "R-4.1.1", "R-4.1.2" }) Directory.CreateDirectory(Path.Combine(_dir, "R", version, "bin"));
        var path = _dir + "\\R\\R-*\\bin\\R.exe";
        Assert.False(PathProbe.Exists(path)); // the first match is not enough: the file must be there
        File.WriteAllText(Path.Combine(_dir, "R", "R-4.1.2", "bin", "R.exe"), "");
        Assert.True(PathProbe.Exists(path));
        Assert.True(PathProbe.Exists(_dir + "\\*\\r-4*\\b*n\\R*"));
        Assert.False(PathProbe.Exists(_dir + "\\R\\S-*\\bin\\R.exe"));
        Assert.False(PathProbe.Exists(_dir + "\\missing\\*\\R.exe"));
    }

    [Fact]
    public void Catalogue_checks_program_files_except_where_the_file_is_unknown()
    {
        var folders = CatalogStore.Default().Programs.Where(p => p.Verify.Any(v => !v.StartsWith("appx:") && Path.GetExtension(v).ToLowerInvariant() is not (".exe" or ".jar"))).Select(p => p.Id);
        Assert.Equal(["dynamic-web-twain", "timetables", "typing-master", "webex"], folders);
    }

    [Fact]
    public void Knows_which_tasks_affect_only_one_account() =>
        Assert.Equal(["system-settings", "desktop-cleanup", "vs-code", "whatsapp", "zoom"], CatalogStore.Default().Programs.Where(p => p.PerUser).Select(p => p.Id));
}
