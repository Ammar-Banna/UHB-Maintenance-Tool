namespace UhbTool.Core;

public static class CommandBuilder
{
    private static string Ext(string file) => Path.GetExtension(file).ToLowerInvariant();

    public static bool IsZip(string file) => Ext(file) == ".zip";
    /// <summary>Every type a step can run. A zip also needs a destination folder.</summary>
    public static readonly string[] Supported = [".exe", ".msi", ".msp", ".msu", ".msix", ".msixbundle", ".appx", ".appxbundle", ".ps1", ".bat", ".cmd", ".reg", ".zip"];
    public static bool IsSupported(string file) => Supported.Contains(Ext(file));

    public static Command Build(InstallStep step, string fullPath)
    {
        if (step.WingetId is { } id)
            return new("winget.exe", $"install --id={id} --source=msstore --accept-source-agreements --accept-package-agreements --disable-interactivity");

        var folder = Path.GetDirectoryName(fullPath);
        return Ext(fullPath) switch
        {
            ".msi" => new("msiexec.exe", $"/i \"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".msp" => new("msiexec.exe", $"/p \"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".msu" => new("wusa.exe", $"\"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".reg" => new("reg.exe", $"import \"{fullPath}\"", folder),
            ".bat" or ".cmd" => new("cmd.exe", $"/d /c \"\"{fullPath}\" {step.Arguments}\"", folder),
            // For everyone who signs in later, and for the current user now.
            ".msix" or ".msixbundle" or ".appx" or ".appxbundle" => new("powershell.exe",
                "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; $p='" + fullPath.Replace("'", "''")
                + "'; Add-AppxProvisionedPackage -Online -SkipLicense -PackagePath $p | Out-Null; Add-AppxPackage -Path $p\"", folder),
            ".ps1" => new("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".exe" => new(fullPath, step.Arguments, folder),
            _ => throw new NotSupportedException(fullPath),
        };
    }
}
