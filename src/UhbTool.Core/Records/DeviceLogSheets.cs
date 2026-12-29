namespace UhbTool.Core;

/// <summary>Lays out the device log for Excel, newest first.</summary>
internal static class DeviceLogSheets
{
    public static List<Sheet> Create(List<LogEntry> entries, IReadOnlySet<string>? knownPrograms, string language) =>
        [Devices(entries, knownPrograms, language), Runs(entries, language)];

    /// <summary>One row per device, with what it still needs.</summary>
    private static Sheet Devices(List<LogEntry> entries, IReadOnlySet<string>? knownPrograms, string language)
    {
        string T(string key) => Text.Get(key, language);
        var summaries = DeviceSummary.FromLog(entries, knownPrograms).OrderByDescending(d => entries.LastIndexOf(d.Last));
        return new(
            T("log.devices"),
            [
                new(T("log.device"), 20), new(T("log.serial"), 20), new(T("log.model"), 28), new(T("log.group"), 18),
                new(T("log.technician"), 20), new(T("log.last"), 18), new(T("log.state"), 14), new(T("log.unfinished"), 44),
                new(T("log.runs"), 12), new(T("log.report"), 42),
            ],
            summaries.Select(Row).ToList());

        IReadOnlyList<Cell> Row(DeviceSummary device) =>
        [
            device.Last.Device,
            device.Last.Serial,
            device.Last.Model,
            GroupName(device.Last, language),
            device.Last.Technician,
            device.Last.Finished,
            device.IsComplete ? new(T("log.complete"), CellStyle.Good) : new(T("log.incomplete"), CellStyle.Bad),
            Text.List(device.Unfinished.Select(t => Text.PickName(t.Name, t.NameAr, language)), language),
            device.Runs,
            device.Last.Report,
        ];
    }

    /// <summary>One row per run.</summary>
    private static Sheet Runs(List<LogEntry> entries, string language)
    {
        string T(string key) => Text.Get(key, language);
        return new(
            T("log.allRuns"),
            [
                new(T("log.date"), 18), new(T("log.device"), 20), new(T("log.serial"), 20), new(T("log.group"), 18),
                new(T("log.technician"), 20), new(T("outcome.Succeeded"), 10), new(T("outcome.Failed"), 10),
                new(T("outcome.Skipped"), 12), new(T("outcome.NotRun"), 12), new(T("log.minutes"), 16), new(T("log.report"), 42),
            ],
            entries.AsEnumerable().Reverse().Select(Row).ToList());

        IReadOnlyList<Cell> Row(LogEntry run)
        {
            var failed = run.Count(Outcome.Failed);
            return
            [
                run.Finished,
                run.Device,
                run.Serial,
                GroupName(run, language),
                run.Technician,
                run.Count(Outcome.Succeeded),
                new(failed, failed > 0 ? CellStyle.Bad : CellStyle.Normal),
                run.Count(Outcome.Skipped),
                run.Count(Outcome.NotRun),
                Math.Ceiling(run.Minutes),
                run.Report,
            ];
        }
    }

    private static string GroupName(LogEntry entry, string language) => Text.PickName(entry.Group, entry.GroupAr, language);
}
