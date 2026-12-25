using System.Net;
using System.Text;

namespace UhbTool.Core;

public sealed record Report(string Device, string Group, DateTime Finished, IReadOnlyList<TaskResult> Results)
{
    public string Serial { get; init; } = "";
    public string Technician { get; init; } = "";
    public int Count(Outcome outcome) => Results.Count(r => r.Outcome == outcome);
    public bool RestartNeeded => Results.Any(r => r.RestartNeeded);

    public string FileName => string.Concat($"{Device}_{Finished:yyyy-MM-dd_HH-mm-ss}.html".Split(Path.GetInvalidFileNameChars()));

    public string Save(string folder, string language)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        File.WriteAllText(path, ToHtml(language), new UTF8Encoding(true));
        return path;
    }

    public string ToHtml(string language)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        string T(string key, params object[] args) => E(new Msg(key, args).In(language));

        string Line(string key, string value) => value == "" ? "" : $"<br>{T(key)}: <bdi>{E(value)}</bdi>";

        var rows = new StringBuilder();
        foreach (var r in Results.OrderBy(r => r.Outcome switch { Outcome.Failed => 0, Outcome.NotRun => 1, Outcome.Succeeded => 2, _ => 3 }))
            rows.Append($"<tr class=\"{r.Outcome}\"><td><bdi>{E(r.Program.DisplayName(language))}</bdi></td><td>{T("outcome." + r.Outcome)}</td><td>{E(r.Detail.In(language))}</td><td>{(r.Duration.TotalSeconds < 1 ? "" : $"<bdi>{(int)r.Duration.TotalMinutes}:{r.Duration.Seconds:00}</bdi>")}</td></tr>\n");

        return $$"""
            <!DOCTYPE html>
            <html lang="{{language}}" dir="{{(language == "ar" ? "rtl" : "ltr")}}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{{E(Device)}}</title>
            <style>
            body{font:15px/1.6 "Segoe UI",Tahoma,sans-serif;color:#2b1a16;max-width:60rem;margin:2.5rem auto;padding:0 1.5rem}
            h1{color:#8c321e;font-size:1.7rem;margin:0}
            table{width:100%;border-collapse:collapse;margin-top:1.5rem}
            th,td{text-align:start;padding:.55rem .6rem;border-bottom:1px solid #e4dcd9;vertical-align:top}
            th{color:#6b5a55;font-weight:600}
            .Failed td:nth-child(2){color:#b3261e;font-weight:600}.Succeeded td:nth-child(2){color:#2e6b3f;font-weight:600}
            </style></head>
            <body>
            <h1>{{T("report.title")}}</h1>
            <p>{{T("report.device")}}: <bdi><b>{{E(Device)}}</b></bdi>{{Line("log.serial", Serial)}}<br>{{T("report.group")}}: {{E(Group)}}{{Line("log.technician", Technician)}}<br>{{T("report.date")}}: <bdi>{{Finished:yyyy-MM-dd HH:mm}}</bdi></p>
            <p><b>{{T("report.summary", Count(Outcome.Succeeded), Count(Outcome.Failed), Count(Outcome.Skipped), Count(Outcome.NotRun))}}</b>{{(RestartNeeded ? "<br>" + T("report.restart") : "")}}</p>
            <table><thead><tr><th>{{T("report.task")}}</th><th>{{T("report.result")}}</th><th>{{T("report.detail")}}</th><th>{{T("report.time")}}</th></tr></thead>
            <tbody>
            {{rows}}</tbody></table>
            </body></html>
            """;
    }
}
