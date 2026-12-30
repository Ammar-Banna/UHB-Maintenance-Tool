namespace UhbTool.Core;

public sealed record DeviceInfo(string Name, string Serial = "", string Model = "")
{
    /// <summary>What makers leave behind when they do not fill in the serial number.</summary>
    private static readonly string[] Placeholders =
    [
        "to be filled", "default string", "system serial", "serial number", "not specified", "not applicable",
        "none", "n/a", "o.e.m", "invalid", "unknown", "123456789", "1234567890",
    ];

    /// <summary>Returns "" for text that is not a real serial number, so that two devices are never taken for one.</summary>
    public static string CleanSerial(string? serial)
    {
        var text = (serial ?? "").Trim();
        var varies = text.Any(char.IsLetterOrDigit) && text.Distinct().Count() > 1;
        return varies && !Placeholders.Any(p => IsPlaceholder(text, p)) ? text : "";
    }

    /// <summary>Phrases may be part of a longer text. A single word or number must be the whole of it, or a real serial could match.</summary>
    private static bool IsPlaceholder(string text, string placeholder) => placeholder.Contains(' ') || placeholder == "o.e.m"
        ? text.Contains(placeholder, StringComparison.OrdinalIgnoreCase)
        : text.Equals(placeholder, StringComparison.OrdinalIgnoreCase);
}
