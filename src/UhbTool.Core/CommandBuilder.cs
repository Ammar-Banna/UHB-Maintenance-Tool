namespace UhbTool.Core;

public static class CommandBuilder
{
    private static string Ext(string file) => Path.GetExtension(file).ToLowerInvariant();

    public static bool IsZip(string file) => Ext(file) == ".zip";
    public static bool IsSupported(string file) => Ext(file) is ".exe" or ".msi" or ".ps1" or ".zip";

    public static Command Build(InstallStep step, string fullPath)
    {
        if (step.WingetId is { } id)
            return new("winget.exe", $"install --id={id} --source=msstore --accept-source-agreements --accept-package-agreements --disable-interactivity");

        var folder = Path.GetDirectoryName(fullPath);
        return Ext(fullPath) switch
        {
            ".msi" => new("msiexec.exe", $"/i \"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".ps1" => new("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{fullPath}\" {step.Arguments}".TrimEnd(), folder),
            ".exe" => new(fullPath, step.Arguments, folder),
            _ => throw new NotSupportedException(fullPath),
        };
    }
}
