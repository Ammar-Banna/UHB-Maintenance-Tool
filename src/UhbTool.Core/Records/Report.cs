using System.Net;
using System.Text;

namespace UhbTool.Core;

/// <summary>The result of one run, saved as a page that any browser opens.</summary>
public sealed record Report(string Device, string Group, DateTime Finished, IReadOnlyList<TaskResult> Results)
{
    private const string Style = """
        body{font:15px/1.6 "Segoe UI",Tahoma,sans-serif;color:#2b1a16;max-width:60rem;margin:2.5rem auto;padding:0 1.5rem}
        h1{color:#8c321e;font-size:1.7rem;margin:0}
        table{width:100%;border-collapse:collapse;margin-top:1.5rem}
        th,td{text-align:start;padding:.55rem .6rem;border-bottom:1px solid #e4dcd9;vertical-align:top}
        th{color:#6b5a55;font-weight:600}
        .Failed td:nth-child(2){color:#b3261e;font-weight:600}
        .Succeeded td:nth-child(2){color:#2e6b3f;font-weight:600}
        """;

    /// <summary>What needs attention comes first.</summary>
    public static readonly IReadOnlyList<Outcome> Order = [Outcome.Failed, Outcome.NotRun, Outcome.Succeeded, Outcome.Skipped];

    public string Serial { get; init; } = "";
    public string Technician { get; init; } = "";

    public bool RestartNeeded => Results.Any(r => r.RestartNeeded);
    public string FileName => string.Concat($"{Device}_{Finished:yyyy-MM-dd_HH-mm-ss}.html".Split(Path.GetInvalidFileNameChars()));

    public int Count(Outcome outcome) => Results.Count(r => r.Outcome == outcome);

    public Msg Summary =>
        new("report.summary", Count(Outcome.Succeeded), Count(Outcome.Failed), Count(Outcome.Skipped), Count(Outcome.NotRun));

    public string Save(string folder, string language)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        File.WriteAllText(path, ToHtml(language), new UTF8Encoding(true));
        return path;
    }

    public string ToHtml(string language)
    {
        string T(string key) => Escape(Text.Get(key, language));
        string Line(string key, string value) => value == "" ? "" : $"{T(key)}: <bdi>{Escape(value)}</bdi><br>";

        var rows = Results.OrderBy(r => Order.ToList().IndexOf(r.Outcome)).Select(r => Row(r, language));
        return $$"""
            <!DOCTYPE html>
            <html lang="{{language}}" dir="{{(language == "ar" ? "rtl" : "ltr")}}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width">
            <title>{{Escape(Device)}}</title>
            <style>
            {{Style}}
            </style>
            </head>
            <body>
            <h1>{{T("report.title")}}</h1>
            <p>
            {{Line("report.device", Device)}}
            {{Line("log.serial", Serial)}}
            {{Line("report.group", Group)}}
            {{Line("log.technician", Technician)}}
            {{Line("report.date", $"{Finished:yyyy-MM-dd HH:mm}")}}
            </p>
            <p><b>{{Escape(Summary.In(language))}}</b>{{(RestartNeeded ? "<br>" + T("report.restart") : "")}}</p>
            <table>
            <thead><tr><th>{{T("report.task")}}</th><th>{{T("report.result")}}</th><th>{{T("report.detail")}}</th><th>{{T("report.time")}}</th></tr></thead>
            <tbody>
            {{string.Join("\n", rows)}}
            </tbody>
            </table>
            </body>
            </html>
            """;
    }

    private static string Row(TaskResult result, string language)
    {
        var time = result.Duration.TotalSeconds < 1 ? "" : $"{(int)result.Duration.TotalMinutes}:{result.Duration.Seconds:00}";
        return $"<tr class=\"{result.Outcome}\">"
            + $"<td><bdi>{Escape(result.Program.DisplayName(language))}</bdi></td>"
            + $"<td>{Escape(Text.Get("outcome." + result.Outcome, language))}</td>"
            + $"<td>{Escape(result.Detail.In(language))}</td>"
            + $"<td><bdi>{time}</bdi></td></tr>";
    }

    private static string Escape(string text) => WebUtility.HtmlEncode(text);
}
