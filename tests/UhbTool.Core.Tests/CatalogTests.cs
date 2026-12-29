using UhbTool.Core;

public sealed class CatalogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb tool أداة ").FullName;
    private string Path_ => Path.Combine(_dir, "catalog.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Default_catalogue_is_valid_and_ships_only_samples()
    {
        var c = CatalogStore.Default();
        Assert.Null(c.Validate());
        Assert.Equal(["Staff Device", "Laptop", "Lab Device"], c.Groups.Select(g => g.Name));
        Assert.Equal(["google-chrome", "notepadpp", "webex", "microsoft-office"], c.Programs.Where(p => p.Action is null).Select(p => p.Id));
        Assert.All(c.Programs.Where(p => p.Action is "shrink-disk" or "boot-logo"), p => Assert.True(p.Sensitive));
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
    [InlineData("""{"programs":[null]}""")]
    [InlineData("""{"programs":[{"id":"a","name":"A","steps":[{"file":"a.exe"}],"verify":null}]}""")]
    [InlineData("""{"programs":[{"id":"a","name":"A","steps":[{"file":"a.exe"}],"verify":[null]}]}""")]
    [InlineData("""{"groups":[{"id":"g","name":"G","programs":null}]}""")]
    [InlineData("""{"groups":[{"id":"g","name":"G","programs":[null]}]}""")]
    [InlineData("""{"programs":[{"id":"a","name":"A","steps":[{"file":"a.exe"}]}],"groups":[{"id":"g","name":"G","programs":["zzz"]}]}""")]
    public void Unusable_file_without_backup_uses_default(string content)
    {
        File.WriteAllText(Path_, content);
        var store = new CatalogStore(Path_);
        Assert.Equal(3, store.Load().Groups.Count);
        Assert.Equal("catalog.usedDefault", store.LoadWarning!.Key);
    }

    [Fact]
    public void Saving_a_new_list_ends_the_warning()
    {
        File.WriteAllText(Path_, "{");
        var store = new CatalogStore(Path_);
        store.Save(store.Load());
        Assert.Null(store.LoadWarning);
        Assert.Equal("{", File.ReadAllText(Path_ + ".damaged"));
    }

    [Fact]
    public void A_program_listed_twice_in_a_group_is_shown_once()
    {
        ProgramDef a = new() { Id = "a", Name = "A", Steps = [new() { File = "a.exe" }] };
        GroupDef group = new() { Id = "g", Name = "G", Programs = ["a", "a"] };
        Assert.Single(new Catalog { Programs = [a], Groups = [group] }.ProgramsOf(group));
    }

    [Fact]
    public void Validation_rejects_duplicates_and_unsupported_files()
    {
        ProgramDef a = new() { Id = "a", Name = "A", Steps = [new() { File = "a.exe" }] };
        Assert.Equal("catalog.duplicate", new Catalog { Programs = [a, a] }.Validate()!.Key);
        Assert.Equal("catalog.badType", new Catalog { Programs = [a with { Steps = [new() { File = "a.txt" }] }] }.Validate()!.Key);
    }
}
