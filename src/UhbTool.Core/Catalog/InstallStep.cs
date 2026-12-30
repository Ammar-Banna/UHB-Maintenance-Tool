namespace UhbTool.Core;

/// <summary>One installer to run. A program may need several, e.g. an English and an Arabic package.</summary>
public sealed record InstallStep
{
    /// <summary>File inside the setupFiles folder. "*" stands for the version; the highest one is used.</summary>
    public string File { get; init; } = "";

    public string Arguments { get; init; } = "";

    /// <summary>An optional step is skipped when its file is missing.</summary>
    public bool Optional { get; init; }

    /// <summary>For .zip files: the folder to extract into.</summary>
    public string? ExtractTo { get; init; }

    /// <summary>For .zip files: the program to place a desktop shortcut for.</summary>
    public string? Shortcut { get; init; }

    /// <summary>Install from winget instead of a file.</summary>
    public string? WingetId { get; init; }
}
