namespace UhbTool.Core;

/// <param name="Last">The latest run.</param>
/// <param name="Unfinished">What the device still needs: tasks that failed or were left out and have not succeeded since.</param>
public sealed record DeviceSummary(LogEntry Last, int Runs, IReadOnlyList<LoggedTask> Unfinished)
{
    public bool IsComplete => Unfinished.Count == 0;

    /// <param name="knownPrograms">Ids still in the catalogue. A task deleted from it is no longer needed.</param>
    public static List<DeviceSummary> FromLog(IEnumerable<LogEntry> entries, IReadOnlySet<string>? knownPrograms = null) =>
        entries.GroupBy(e => e.Key).Select(device =>
        {
            var unfinished = FindUnfinished(device).Where(t => knownPrograms?.Contains(t.Id) ?? true).ToList();
            return new DeviceSummary(device.Last(), device.Count(), unfinished);
        }).ToList();

    /// <summary>Follows the order written, because a device's clock may be wrong.</summary>
    private static IEnumerable<LoggedTask> FindUnfinished(IEnumerable<LogEntry> runs)
    {
        var unfinished = new Dictionary<string, LoggedTask>();
        var done = new HashSet<string>();
        foreach (var run in runs)
        {
            foreach (var task in run.Tasks.Concat(run.Others.Where(t => t.Outcome == Outcome.Skipped)))
            {
                if (task.Outcome is Outcome.Succeeded or Outcome.Skipped)
                {
                    done.Add(task.Id);
                    unfinished.Remove(task.Id);
                }
                else
                {
                    done.Remove(task.Id);
                    unfinished[task.Id] = task;
                }
            }
            // Some tasks cannot be recognised as done later, so an earlier success still counts.
            foreach (var task in run.Others.Where(t => t.Outcome == Outcome.NotRun && !done.Contains(t.Id)))
                unfinished.TryAdd(task.Id, task);
        }
        return unfinished.Values;
    }
}
