using System.IO;

namespace UhbTool.App;

/// <summary>Where the tool keeps its files, beside the program on the USB.</summary>
public sealed record DataFolder(string Root)
{
    public string Setup => Path.Combine(Root, "setupFiles");
    public string Reports => Path.Combine(Root, "reports");
    public string BootLogo => Path.Combine(Root, "bootLogo");
    public string Catalog => Path.Combine(Root, "catalog.json");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Log => Path.Combine(Root, "devices.jsonl");
    public string Workbook => Path.Combine(Root, "devices.xlsx");
}
