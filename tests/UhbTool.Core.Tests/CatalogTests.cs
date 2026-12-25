using UhbTool.Core;

public sealed class CatalogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb tool أداة ").FullName;
    private string Path_ => Path.Combine(_dir, "catalog.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Default_catalogue_is_valid_and_keeps_every_group()
    {
        var c = CatalogStore.Default();
        Assert.Null(c.Validate());
        Assert.Equal(["Staff Device", "Laptop", "Lab Device"], c.Groups.Select(g => g.Name));
        // 18, 20 and 23 tasks in the old tool, plus boot logo and desktop cleanup, which were buttons or hidden.
        Assert.Equal([20, 22, 25], c.Groups.Select(g => g.Programs.Count));
    }

    [Fact]
    public void Risky_tasks_are_sensitive_and_old_mistakes_are_fixed()
    {
        var c = CatalogStore.Default();
        ProgramDef P(string id) => c.Programs.Single(p => p.Id == id);
        Assert.True(P("shrink-disk").Sensitive);
        Assert.True(P("boot-logo").Sensitive);
        Assert.Contains("Python39", P("python").Verify.Single());
        Assert.StartsWith("-q ", P("visual-paradigm").Steps[0].Arguments);
    }

    [Fact]
    public void Every_installer_has_a_verification_path() =>
        Assert.All(CatalogStore.Default().Programs.Where(p => p.Action is null), p => Assert.NotEmpty(p.Verify));

    [Fact]
    public void Saves_and_loads_arabic_names()
    {
        var store = new CatalogStore(Path_);
        store.Save(CatalogStore.Default());
        var loaded = store.Load();
        Assert.Equal("أجهزة المعامل", loaded.Groups[2].NameAr);
        Assert.Null(store.LoadWarning);
        Assert.Contains("أجهزة المعامل", File.ReadAllText(Path_));
    }

    [Fact]
    public void Damaged_file_falls_back_to_backup_and_is_kept()
    {
        var store = new CatalogStore(Path_);
        var c = CatalogStore.Default();
        store.Save(c with { Groups = [c.Groups[0]] });
        store.Save(c with { Groups = [c.Groups[0]] });
        File.WriteAllText(Path_, "{ broken");
        Assert.Single(store.Load().Groups);
        Assert.Equal("catalog.usedBackup", store.LoadWarning!.Key);
        Assert.Equal("{ broken", File.ReadAllText(Path_ + ".damaged"));
    }

    [Theory]
    [InlineData("""{"programs":null}""")]
    [InlineData("""{"programs":[{"id":"a","name":"A","steps":[{"file":"a.exe"}]}],"groups":[{"id":"g","name":"G","programs":["zzz"]}]}""")]
    public void Unusable_file_without_backup_uses_default(string content)
    {
        File.WriteAllText(Path_, content);
        var store = new CatalogStore(Path_);
        Assert.Equal(3, store.Load().Groups.Count);
        Assert.Equal("catalog.usedDefault", store.LoadWarning!.Key);
    }

    [Fact]
    public void Validation_rejects_duplicates_and_unsupported_files()
    {
        ProgramDef a = new() { Id = "a", Name = "A", Steps = [new() { File = "a.exe" }] };
        Assert.Equal("catalog.duplicate", new Catalog { Programs = [a, a] }.Validate()!.Key);
        Assert.Equal("catalog.badType", new Catalog { Programs = [a with { Steps = [new() { File = "a.txt" }] }] }.Validate()!.Key);
    }
}
