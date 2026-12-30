using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UhbTool.Core;

/// <summary>
/// Keeps one line per run in a text file, which survives a USB being pulled out. The Excel file is made from it,
/// so nothing is lost when Excel has that file open or someone deletes it.
/// </summary>
public sealed class DeviceLog(string linesPath, string workbookPath)
{
    private static readonly JsonSerializerOptions LineOptions =
        new(Json.Options) { WriteIndented = false, Converters = { new JsonStringEnumConverter() } };

    public string WorkbookPath => workbookPath;

    public void Add(LogEntry entry)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(linesPath)!);
        using var file = new FileStream(linesPath, FileMode.OpenOrCreate, FileAccess.ReadWrite);
        // Half a line from an interrupted save must not swallow this one.
        var start = EndsMidLine(file) ? "\n" : "";
        file.Seek(0, SeekOrigin.End);
        file.Write(Encoding.UTF8.GetBytes(start + JsonSerializer.Serialize(entry, LineOptions) + "\n"));
        file.Flush(flushToDisk: true);
    }

    public List<LogEntry> Read() =>
        File.Exists(linesPath) ? File.ReadLines(linesPath).Select(ReadLine).OfType<LogEntry>().ToList() : [];

    /// <summary>Makes the Excel file again from every run so far.</summary>
    public void SaveWorkbook(string language, IReadOnlySet<string>? knownPrograms = null) =>
        Workbook.Save(workbookPath, DeviceLogSheets.Create(Read(), knownPrograms, language), rightToLeft: language == "ar");

    private static bool EndsMidLine(FileStream file)
    {
        if (file.Length == 0) return false;
        file.Seek(-1, SeekOrigin.End);
        return file.ReadByte() != '\n';
    }

    /// <summary>Returns null for a damaged line; the rest of the log is still good.</summary>
    private static LogEntry? ReadLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try { return JsonSerializer.Deserialize<LogEntry>(line, LineOptions); }
        catch (JsonException) { return null; }
    }
}
