using System.Reflection.PortableExecutable;
using System.Text;

namespace UhbTool.Core;

/// <summary>The parts of an .exe that tell what built it.</summary>
/// <param name="Program">The program itself.</param>
/// <param name="Attached">The start of whatever is attached after it.</param>
internal sealed record ExecutableFile(byte[] Program, byte[] Attached, IReadOnlyList<string> Sections)
{
    private const int ProgramLimit = 64 << 20, AttachedLimit = 1 << 20, ValueLimit = 200;

    /// <summary>Returns null when the file is not a real program.</summary>
    public static ExecutableFile? Read(string path)
    {
        using var file = File.OpenRead(path);
        try
        {
            var sections = new PEHeaders(file).SectionHeaders;
            var end = sections.Max(s => (long)s.PointerToRawData + s.SizeOfRawData);
            return new(ReadPart(0, Math.Min(end, ProgramLimit)), ReadPart(end, AttachedLimit), sections.Select(s => s.Name).ToList());
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException) { return null; }

        byte[] ReadPart(long start, long length)
        {
            var buffer = new byte[Math.Clamp(file.Length - start, 0, length)];
            file.Position = Math.Min(start, file.Length);
            file.ReadExactly(buffer);
            return buffer;
        }
    }

    public bool ProgramContains(string text) => Contains(Program, text);
    public bool AttachedContains(string text) => Contains(Attached, text);

    /// <summary>Reads a value from the file's version details, which are stored as UTF-16 "key, padding, value".</summary>
    public string? VersionDetail(string key)
    {
        var name = Encoding.Unicode.GetBytes(key + "\0");
        for (var from = 0; Program.AsSpan(from).IndexOf(name) is >= 0 and var found; from += found + name.Length)
            if (ValueAt(from + found + name.Length) is { } value) return value;
        return null;
    }

    private string? ValueAt(int at)
    {
        while (at % 4 != 0 && CharAt(at) == '\0') at += 2; // padding
        var value = new StringBuilder();
        for (; value.Length < ValueLimit && CharAt(at) is { } c and not '\0'; at += 2) value.Append(c);

        var text = value.ToString().Trim();
        // The same words also appear in program code, followed by registry paths or format strings.
        var isCode = text.Any(c => char.IsControl(c) || c is '\\' or '%' or '{');
        return text == "" || isCode ? null : text;
    }

    private char? CharAt(int at) => at + 1 < Program.Length ? (char)(Program[at] | Program[at + 1] << 8) : null;

    private static bool Contains(ReadOnlySpan<byte> data, string text) =>
        data.IndexOf(Encoding.ASCII.GetBytes(text)) >= 0 || data.IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;
}
