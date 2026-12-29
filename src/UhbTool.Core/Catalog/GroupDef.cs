namespace UhbTool.Core;

/// <summary>A kind of device, and the tasks it needs.</summary>
public sealed record GroupDef
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string NameAr { get; init; } = "";

    /// <summary>Ids of the programs, in the order shown.</summary>
    public List<string> Programs { get; init; } = [];

    public string DisplayName(string language) => Text.PickName(Name, NameAr, language);
}
