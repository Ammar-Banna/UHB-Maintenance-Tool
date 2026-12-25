using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UhbTool.Core;

public sealed record DeviceInfo(string Name, string Serial = "", string Model = "")
{
    // What makers leave behind when they do not fill in the serial number.
    private static readonly string[] Placeholders = ["to be filled", "default string", "system serial", "serial number", "not specified", "not applicable", "none", "n/a", "o.e.m", "invalid", "unknown"];

    /// <summary>Returns "" for text that is not a real serial number, so that two devices are never taken for one.</summary>
    public static string CleanSerial(string? serial)
    {
        var text = (serial ?? "").Trim();
        var real = text.Any(char.IsLetterOrDigit) && text.Distinct().Count() > 1 && text != "123456789" && text != "1234567890"
            && !Placeholders.Any(p => text.Contains(p, StringComparison.OrdinalIgnoreCase));
        return real ? text : "";
    }
}

public sealed record LoggedTask(string Id, string Name, string NameAr, Outcome Outcome);

/// <summary>One finished run on one device.</summary>
public sealed record LogEntry
{
    public string Device { get; init; } = "";
    public string Serial { get; init; } = "";
    public string Model { get; init; } = "";
    public string Group { get; init; } = "";
    public string GroupAr { get; init; } = "";
    public string Technician { get; init; } = "";
    public DateTime Finished { get; init; }
    public double Minutes { get; init; }
    public string Report { get; init; } = "";
    public List<LoggedTask> Tasks { get; init; } = [];

    public int Count(Outcome outcome) => Tasks.Count(t => t.Outcome == outcome);
    /// <summary>The device name can change or repeat, so it is used only when there is no serial number.</summary>
    [JsonIgnore]
    public string Key => (Serial != "" ? "serial:" + Serial : "name:" + Device).ToUpperInvariant();
}

/// <param name="Last">The latest run.</param>
/// <param name="Unfinished">Tasks that failed or did not run, and have not succeeded in a later run.</param>
public sealed record DeviceSummary(LogEntry Last, int Runs, IReadOnlyList<LoggedTask> Unfinished);

/// <summary>
/// Keeps one line per run in a text file, which survives a USB being pulled out. The Excel file is made from it,
/// so nothing is lost when Excel has that file open or someone deletes it.
/// </summary>
public sealed class DeviceLog(string linesPath, string workbookPath)
{
    private static readonly JsonSerializerOptions Line = new(Json.Options) { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    public string WorkbookPath => workbookPath;

    public void Add(LogEntry entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(linesPath)!);
        using var file = new FileStream(linesPath, FileMode.OpenOrCreate, FileAccess.ReadWrite);
        // Half a line from an interrupted save must not swallow this one.
        var broken = false;
        if (file.Length > 0) { file.Seek(-1, SeekOrigin.End); broken = file.ReadByte() != '\n'; }
        file.Seek(0, SeekOrigin.End);
        file.Write(Encoding.UTF8.GetBytes((broken ? "\n" : "") + JsonSerializer.Serialize(entry, Line) + "\n"));
        file.Flush(flushToDisk: true);
    }

    public List<LogEntry> Read()
    {
        if (!File.Exists(linesPath)) return [];
        var entries = new List<LogEntry>();
        foreach (var line in File.ReadLines(linesPath).Where(l => l.Trim() != ""))
        {
            try { if (JsonSerializer.Deserialize<LogEntry>(line, Line) is { Tasks: not null } entry) entries.Add(entry); }
            catch (JsonException) { } // the rest of the log is still good
        }
        return entries;
    }

    public static List<DeviceSummary> Summarize(IEnumerable<LogEntry> entries) => entries.GroupBy(e => e.Key).Select(device =>
    {
        // In the order written: a device's clock may be wrong.
        var unfinished = new Dictionary<string, LoggedTask>();
        foreach (var task in device.SelectMany(e => e.Tasks))
            if (task.Outcome is Outcome.Failed or Outcome.NotRun) unfinished[task.Id] = task; else unfinished.Remove(task.Id);
        return new DeviceSummary(device.Last(), device.Count(), [.. unfinished.Values]);
    }).ToList();

    /// <summary>Makes the Excel file: one sheet with the state of each device, one with every run. Newest first.</summary>
    public void SaveWorkbook(string language)
    {
        var entries = Read();
        string T(string key) => new Msg(key).In(language);
        string Group(LogEntry e) => Text.PickName(e.Group, e.GroupAr, language);

        var devices = new Sheet(T("log.devices"),
            [(T("log.device"), 20), (T("log.serial"), 20), (T("log.model"), 28), (T("log.group"), 18), (T("log.technician"), 20), (T("log.last"), 18), (T("log.state"), 14), (T("log.unfinished"), 44), (T("log.runs"), 12), (T("log.report"), 42)],
            Summarize(entries).OrderByDescending(d => entries.LastIndexOf(d.Last)).Select(d => (IReadOnlyList<Cell>)
            [
                d.Last.Device, d.Last.Serial, d.Last.Model, Group(d.Last), d.Last.Technician, d.Last.Finished,
                d.Unfinished.Count == 0 ? new(T("log.complete"), CellStyle.Good) : new(T("log.incomplete"), CellStyle.Bad),
                string.Join(language == "ar" ? "، " : ", ", d.Unfinished.Select(t => Text.PickName(t.Name, t.NameAr, language))), d.Runs, d.Last.Report,
            ]).ToList());

        var runs = new Sheet(T("log.allRuns"),
            [(T("log.date"), 18), (T("log.device"), 20), (T("log.serial"), 20), (T("log.group"), 18), (T("log.technician"), 20), (T("outcome.Succeeded"), 10), (T("outcome.Failed"), 10), (T("outcome.Skipped"), 12), (T("outcome.NotRun"), 12), (T("log.minutes"), 16), (T("log.report"), 42)],
            entries.AsEnumerable().Reverse().Select(e => (IReadOnlyList<Cell>)
            [
                e.Finished, e.Device, e.Serial, Group(e), e.Technician, e.Count(Outcome.Succeeded),
                new(e.Count(Outcome.Failed), e.Count(Outcome.Failed) > 0 ? CellStyle.Bad : CellStyle.Normal), e.Count(Outcome.Skipped), e.Count(Outcome.NotRun), Math.Ceiling(e.Minutes), e.Report,
            ]).ToList());

        Workbook.Save(workbookPath, [devices, runs], rightToLeft: language == "ar");
    }
}
