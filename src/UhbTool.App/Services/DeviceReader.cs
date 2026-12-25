using System.ComponentModel;
using System.Text.Json;
using UhbTool.Core;

namespace UhbTool.App.Services;

public static class DeviceReader
{
    private sealed record Raw(string? Serial, string? Maker, string? Model);

    /// <summary>Reads the serial number and model. Without them the device is still logged by name.</summary>
    public static DeviceInfo Read()
    {
        try
        {
            var raw = JsonSerializer.Deserialize<Raw>(WindowsHost.PowerShell("""
                $b = Get-CimInstance Win32_BIOS -OperationTimeoutSec 15
                $c = Get-CimInstance Win32_ComputerSystem -OperationTimeoutSec 15
                @{ serial = "$($b.SerialNumber)"; maker = "$($c.Manufacturer)"; model = "$($c.Model)" } | ConvertTo-Json -Compress
                """), Json.Options)!;
            var (maker, model) = ((raw.Maker ?? "").Trim(), (raw.Model ?? "").Trim());
            return new(Environment.MachineName, DeviceInfo.CleanSerial(raw.Serial), model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? model : $"{maker} {model}".Trim());
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or Win32Exception) { return new(Environment.MachineName); }
    }
}
