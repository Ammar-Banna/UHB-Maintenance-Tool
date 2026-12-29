using System.Text.RegularExpressions;
using UhbTool.Core;

public class SupportTests
{
    private const long G = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(238, 73)]
    [InlineData(476, 249)]
    [InlineData(931, 636)]
    public void Splits_common_disks_like_the_old_tool(long diskGb, long backupGb)
    {
        var (plan, problem) = DiskPlan.Create(new(diskGb * G, (diskGb - 1) * G, 40 * G, false, 3));
        Assert.Null(problem);
        Assert.Equal(backupGb, DiskPlan.Gb(plan!.BackupSize));
        Assert.Equal(plan.CurrentSystemSize, plan.NewSystemSize + plan.BackupSize);
    }

    [Theory]
    [InlineData(119, 118, 40, false, "disk.unsupportedSize")]
    [InlineData(1863, 1862, 40, false, "disk.unsupportedSize")]
    [InlineData(600, 599, 40, false, "disk.notEnough")] // the old tool asked C for more than its whole size here
    [InlineData(476, 475, 220, false, "disk.notEnough")]
    [InlineData(476, 475, 40, true, "disk.mbrFull")]
    public void Refuses_unsafe_splits(long disk, long c, long min, bool mbr, string key)
    {
        var (plan, problem) = DiskPlan.Create(new(disk * G, c * G, min * G, mbr, 4));
        Assert.Null(plan);
        Assert.Equal(key, problem!.Key);
    }

    [Fact]
    public void Password_hash_verifies_and_is_salted()
    {
        var hash = PasswordHash.Create("كلمة سر 123");
        Assert.True(PasswordHash.Verify("كلمة سر 123", hash));
        Assert.False(PasswordHash.Verify("other", hash));
        Assert.False(PasswordHash.Verify("other", "garbage"));
        Assert.NotEqual(hash, PasswordHash.Create("كلمة سر 123"));
    }

    [Fact]
    public void Damaged_settings_are_not_a_first_run()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "{");
        var store = new SettingsStore(file);
        store.Load();
        Assert.True(store.Unreadable);
        File.Delete(file);
    }

    [Fact]
    public void Both_languages_use_the_same_placeholders() => Assert.All(Text.All, e =>
    {
        static IEnumerable<string> Slots(string s) => Regex.Matches(s, @"\{\d\}").Select(m => m.Value).Order();
        Assert.NotEqual("", e.Value.Ar);
        Assert.NotEqual("", e.Value.En);
        Assert.Equal(Slots(e.Value.Ar), Slots(e.Value.En));
    });

    [Fact]
    public void Names_keep_their_direction_in_arabic()
    {
        Assert.Equal("Notepad++\u200E", Text.PickName("Notepad++", "", "ar"));
        Assert.Equal("Notepad++", Text.PickName("Notepad++", "", "en"));
        Assert.Equal("وورد", Text.PickName("Word", "وورد", "ar"));
    }

    private static IEnumerable<string> Sources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "src"))) root = root.Parent;
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.EndsWith("Texts.cs") && !f.Contains($"{separator}obj{separator}"))
            .Select(File.ReadAllText);
    }

    [Fact]
    public void Every_key_used_in_the_source_exists()
    {
        var used = Sources().SelectMany(text => Regex.Matches(text, @"(?:(?:\bnew|\bMsg|\bT|Loc\.Get)\(""|app:T )([a-z]+\.[A-Za-z]+)\b").Select(m => m.Groups[1].Value));
        Assert.DoesNotContain(used, k => !k.EndsWith(".exe") && !Text.All.ContainsKey(k));
    }

    [Fact]
    public void Every_text_is_used()
    {
        var source = string.Concat(Sources());
        Assert.DoesNotContain(Text.All.Keys, key => !source.Contains(key) && !key.StartsWith("outcome."));
    }

    [Theory]
    [InlineData("ar", "rtl")]
    [InlineData("en", "ltr")]
    public void Report_escapes_names_and_lists_failures_first(string language, string dir)
    {
        TaskResult R(string name, Outcome o) => new(new() { Id = name, Name = name }, o, new("result.error", "<b>"), TimeSpan.FromSeconds(75));
        var report = new Report("PC<1>", "Lab", new(2026, 1, 2, 3, 4, 5), [R("good", Outcome.Succeeded), R("<bad>", Outcome.Failed)]);
        var html = report.ToHtml(language);
        Assert.Contains($"dir=\"{dir}\"", html);
        Assert.DoesNotContain("<bad>", html);
        Assert.True(html.IndexOf("&lt;bad&gt;") < html.IndexOf("good"));
        Assert.Contains("1:15", html);
        Assert.EndsWith("_2026-01-02_03-04-05.html", report.FileName);
    }
}
