using System.Diagnostics;
using System.Text;

namespace UhbTool.App;

public static class PowerShell
{
    /// <summary>
    /// Runs a script and returns its output. Throws <see cref="InvalidOperationException"/> with the script's own message
    /// when it fails, or when it takes longer than <paramref name="limit"/>.
    /// </summary>
    public static string Run(string script, TimeSpan? limit = null)
    {
        var full = $$"""
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            try {
            {{script}}
            } catch { [Console]::Out.Write($_.Exception.Message); exit 1 }
            """;
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -EncodedCommand {encoded}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        })!;

        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(limit ?? Timeout.InfiniteTimeSpan))
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("Windows PowerShell did not answer in time.");
        }
        var text = output.GetAwaiter().GetResult().Trim();
        return process.ExitCode == 0 ? text : throw new InvalidOperationException(text);
    }
}
