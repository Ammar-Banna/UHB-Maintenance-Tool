using System.IO.Compression;
using System.Xml.Linq;
using UhbTool.Core;

public sealed class DeviceLogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb سجل ").FullName;
    private string Lines => Path.Combine(_dir, "devices.jsonl");
    private string Book => Path.Combine(_dir, "devices.xlsx");
    private readonly DeviceLog _log;
    public DeviceLogTests() => _log = new(Lines, Book);
    public void Dispose() => Directory.Delete(_dir, true);

    private static LogEntry Run(string name, string serial, params (string Id, Outcome Outcome)[] tasks) => new()
    {
        Device = name,
        Serial = serial,
        Model = "HP <ProBook> & more",
        Group = "Staff Device",
        GroupAr = "أجهزة الموظفين",
        Technician = "=1+1",
        Finished = new(2026, 12, 25, 9, 30, 0),
        Minutes = 12.2,
        Report = name + ".html",
        Tasks = tasks.Select(t => new LoggedTask(t.Id, t.Id, "", t.Outcome)).ToList(),
    };

    [Fact]
    public void A_later_success_completes_the_device_even_after_a_rename()
    {
        _log.Add(Run("PC-1", "S1", ("a", Outcome.Succeeded), ("b", Outcome.Failed), ("c", Outcome.NotRun)));
        _log.Add(Run("PC-2", "S2", ("a", Outcome.Failed)));
        _log.Add(Run("NEW-NAME", "s1", ("b", Outcome.Succeeded)));
        var devices = DeviceSummary.FromLog(_log.Read());
        Assert.Equal(2, devices.Count);
        Assert.Equal(("NEW-NAME", 2), (devices[0].Last.Device, devices[0].Runs));
        Assert.Equal(["c"], devices[0].Unfinished.Select(t => t.Id));

        _log.Add(Run("NEW-NAME", "S1", ("c", Outcome.Skipped)));
        Assert.Empty(DeviceSummary.FromLog(_log.Read())[0].Unfinished);
    }

    private static LogEntry WithOthers(LogEntry run, params (string Id, Outcome Outcome)[] others) =>
        run with { Others = others.Select(t => new LoggedTask(t.Id, t.Id, "", t.Outcome)).ToList() };

    [Fact]
    public void A_device_is_complete_only_when_nothing_in_its_group_is_left()
    {
        _log.Add(WithOthers(Run("A", "S1", ("settings", Outcome.Succeeded)), ("chrome", Outcome.NotRun), ("webex", Outcome.Skipped)));
        Assert.Equal(["chrome"], DeviceSummary.FromLog(_log.Read())[0].Unfinished.Select(t => t.Id));

        // Leaving out a task that has already succeeded changes nothing.
        _log.Add(WithOthers(Run("A", "S1", ("chrome", Outcome.Succeeded)), ("settings", Outcome.NotRun)));
        Assert.True(DeviceSummary.FromLog(_log.Read())[0].IsComplete);
    }

    [Fact]
    public void A_failed_task_is_done_when_it_is_found_installed_later()
    {
        _log.Add(Run("A", "S1", ("a", Outcome.Failed)));
        _log.Add(WithOthers(Run("A", "S1", ("b", Outcome.Succeeded)), ("a", Outcome.Skipped)));
        Assert.True(DeviceSummary.FromLog(_log.Read())[0].IsComplete);
    }

    [Fact]
    public void A_program_deleted_from_the_list_is_no_longer_needed()
    {
        _log.Add(Run("A", "S1", ("old", Outcome.Failed), ("b", Outcome.Failed)));
        Assert.Equal(["b"], DeviceSummary.FromLog(_log.Read(), new HashSet<string> { "b" })[0].Unfinished.Select(t => t.Id));
    }

    [Fact]
    public void Devices_without_a_serial_are_told_apart_by_name() =>
        Assert.Equal(2, DeviceSummary.FromLog([Run("A", ""), Run("B", ""), Run("a", "")]).Count);

    [Theory]
    [InlineData(" 5CD1234XYZ ", "5CD1234XYZ")]
    [InlineData("To be filled by O.E.M.", "")]
    [InlineData("Default string", "")]
    [InlineData("0000000", "")]
    [InlineData("None", "")]
    [InlineData("PF3NONE7", "PF3NONE7")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Ignores_placeholder_serials(string? given, string expected) => Assert.Equal(expected, DeviceInfo.CleanSerial(given));

    [Fact]
    public void An_interrupted_save_loses_only_its_own_line()
    {
        _log.Add(Run("A", "1a"));
        File.AppendAllText(Lines, "{\"device\":\"half");
        _log.Add(Run("B", "2b"));
        Assert.Equal(["A", "B"], _log.Read().Select(e => e.Device));
    }

    [Theory]
    [InlineData("ar", "الأجهزة", "غير مكتمل")]
    [InlineData("en", "Devices", "Incomplete")]
    public void Writes_a_workbook_that_keeps_text_as_text(string language, string sheet, string state)
    {
        _log.Add(Run("PC-1", "S1", ("a", Outcome.Failed)));
        _log.SaveWorkbook(language);
        _log.SaveWorkbook(language); // replaces the old file
        using var zip = ZipFile.OpenRead(Book);
        XDocument Part(string name) { using var s = zip.GetEntry(name)!.Open(); return XDocument.Load(s); }
        foreach (var entry in zip.Entries) Part(entry.FullName);
        Assert.Contains(sheet, Part("xl/workbook.xml").ToString());
        var cells = Part("xl/worksheets/sheet1.xml").Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value).ToList();
        Assert.Contains(state, cells);
        Assert.Contains("=1+1", cells); // never a formula
        Assert.Contains("HP <ProBook> & more", cells);
        Assert.Equal(language == "ar", Part("xl/worksheets/sheet1.xml").ToString().Contains("rightToLeft"));
    }

    [Fact]
    public void The_latest_device_comes_first()
    {
        foreach (var name in new[] { "A", "B", "A" }) _log.Add(Run(name, "", ("a", Outcome.Succeeded)));
        _log.SaveWorkbook("en");
        using var zip = ZipFile.OpenRead(Book);
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var rows = XDocument.Load(sheet).Descendants().Where(e => e.Name.LocalName == "row").Skip(1).Select(r => r.Elements().First().Value);
        Assert.Equal(["A", "B"], rows);
    }

    [Fact]
    public void An_open_workbook_does_not_stop_the_log()
    {
        _log.Add(Run("A", "1a"));
        Directory.CreateDirectory(Book); // stands in for a file that cannot be replaced
        Assert.ThrowsAny<Exception>(() => _log.SaveWorkbook("ar"));
        Assert.Single(_log.Read());
    }
}
