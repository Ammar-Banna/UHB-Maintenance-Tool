using System.ComponentModel;
using System.Text.Json;
using UhbTool.Core;

namespace UhbTool.App;

public static class DeviceReader
{
    private sealed record Answer(string Serial, string Maker, string Model);

    /// <summary>Reads the serial number and model. Without them the device is still logged by name.</summary>
    public static DeviceInfo Read()
    {
        try
        {
            var json = PowerShell.Run("""
                $b = Get-CimInstance Win32_BIOS -OperationTimeoutSec 15
                $c = Get-CimInstance Win32_ComputerSystem -OperationTimeoutSec 15
                @{ serial = "$($b.SerialNumber)"; maker = "$($c.Manufacturer)".Trim(); model = "$($c.Model)".Trim() } | ConvertTo-Json -Compress
                """, TimeSpan.FromMinutes(1));
            var answer = JsonSerializer.Deserialize<Answer>(json, Json.Options)!;
            var namesMaker = answer.Model.StartsWith(answer.Maker, StringComparison.OrdinalIgnoreCase);
            var model = namesMaker ? answer.Model : $"{answer.Maker} {answer.Model}".Trim();
            return new(Environment.MachineName, DeviceInfo.CleanSerial(answer.Serial), model);
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or Win32Exception)
        {
            return new(Environment.MachineName);
        }
    }
}
