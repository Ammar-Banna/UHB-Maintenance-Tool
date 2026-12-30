using System.Globalization;

namespace UhbTool.Core;

/// <summary>A message that is put into words only when shown, so it can switch language.</summary>
public sealed record Msg(string Key, params object[] Args)
{
    public string In(string language) => Text.Get(Key, language, Args);
}

public static class Text
{
    /// <summary>Shown as part of the text's own direction, without being visible.</summary>
    private const char LeftToRightMark = '\u200E';

    public static IReadOnlyDictionary<string, (string Ar, string En)> All => Texts.Table;

    public static string Get(string key, string language, params object[] args)
    {
        if (!Texts.Table.TryGetValue(key, out var entry)) return key;
        var text = language == "ar" ? entry.Ar : entry.En;
        return args.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, args);
    }

    /// <summary>The name to show. A mark keeps "Notepad++" from turning into "++Notepad" inside Arabic text.</summary>
    public static string PickName(string name, string nameAr, string language)
    {
        if (language != "ar") return name;
        if (nameAr != "") return nameAr;
        return name.Length > 0 && !char.IsLetterOrDigit(name[^1]) ? name + LeftToRightMark : name;
    }

    public static string List(IEnumerable<string> items, string language) => string.Join(language == "ar" ? "، " : ", ", items);
}
