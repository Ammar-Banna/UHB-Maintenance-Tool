namespace UhbTool.Core;

/// <summary>Turns an installer file into the command that runs it.</summary>
public static class CommandBuilder
{
    /// <summary>Every type a step can run. A zip also needs a destination folder.</summary>
    public static readonly string[] Supported =
        [".exe", ".msi", ".msp", ".msu", ".msix", ".msixbundle", ".appx", ".appxbundle", ".ps1", ".bat", ".cmd", ".reg", ".zip"];

    public static bool IsSupported(string file) => Supported.Contains(Extension(file));
    public static bool IsZip(string file) => Extension(file) == ".zip";

    /// <param name="interactive">Shows the window of a script, so that the technician can answer it.</param>
    public static Command Build(InstallStep step, string fullPath, bool interactive = false)
    {
        if (step.WingetId is { } id) return Winget(id);

        var folder = Path.GetDirectoryName(fullPath);
        Command Run(string program, string arguments, bool hidden = true) => new(program, arguments.TrimEnd(), folder, hidden);

        return Extension(fullPath) switch
        {
            ".exe" => new(fullPath, step.Arguments, folder),
            ".msi" => Run("msiexec.exe", $"/i \"{fullPath}\" {step.Arguments}"),
            ".msp" => Run("msiexec.exe", $"/p \"{fullPath}\" {step.Arguments}"),
            ".msu" => Run("wusa.exe", $"\"{fullPath}\" {step.Arguments}"),
            ".reg" => Run("reg.exe", $"import \"{fullPath}\""),
            ".bat" or ".cmd" => Run("cmd.exe", $"/d /c \"\"{fullPath}\" {step.Arguments}\"", hidden: !interactive),
            ".ps1" => Run("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{fullPath}\" {step.Arguments}", hidden: !interactive),
            ".msix" or ".msixbundle" or ".appx" or ".appxbundle" => Run("powershell.exe", StorePackage(fullPath)),
            _ => throw new NotSupportedException(fullPath),
        };
    }

    private static string Extension(string file) => Path.GetExtension(file).ToLowerInvariant();

    private static Command Winget(string id) => new("winget.exe",
        $"install --id={id} --source=msstore --accept-source-agreements --accept-package-agreements --disable-interactivity", Hidden: true);

    /// <summary>For everyone who signs in later, and for the current user now.</summary>
    private static string StorePackage(string path) =>
        $"-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; $p='{path.Replace("'", "''")}'; "
        + "Add-AppxProvisionedPackage -Online -SkipLicense -PackagePath $p | Out-Null; Add-AppxPackage -Path $p\"";
}
