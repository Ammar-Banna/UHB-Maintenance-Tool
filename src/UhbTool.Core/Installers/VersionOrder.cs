using System.Numerics;
using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>Orders file names by the versions inside them: 8.8, then 8.8.1, then 8.10.</summary>
public sealed partial class VersionOrder : IComparer<string>
{
    public static readonly VersionOrder Instance = new();

    public int Compare(string? a, string? b)
    {
        // A whole version is one part, so 8.8 is not compared with the "8.8" inside 8.8.1.
        var (x, y) = (Split(a), Split(b));
        foreach (var (left, right) in x.Zip(y))
        {
            var order = char.IsDigit(left[0]) && char.IsDigit(right[0])
                ? CompareVersions(left, right)
                : string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
            if (order != 0) return order;
        }
        return x.Count.CompareTo(y.Count);
    }

    private static int CompareVersions(string a, string b)
    {
        var (x, y) = (Numbers(a), Numbers(b));
        foreach (var (left, right) in x.Zip(y))
            if (left.CompareTo(right) is var order and not 0) return order;
        return x.Count.CompareTo(y.Count);
    }

    private static List<string> Split(string? name) => Part().Matches(name ?? "").Select(m => m.Value).ToList();
    private static List<BigInteger> Numbers(string version) => Number().Matches(version).Select(m => BigInteger.Parse(m.Value)).ToList();

    [GeneratedRegex(@"[0-9]+([._-][0-9]+)*|[^0-9]+")]
    private static partial Regex Part();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Number();
}
