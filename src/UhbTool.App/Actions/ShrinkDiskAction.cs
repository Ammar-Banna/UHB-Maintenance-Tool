using System.ComponentModel;
using System.Text.Json;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Shrinks C and creates the BackupDrive partition.</summary>
public sealed class ShrinkDiskAction : IBuiltInAction
{
    /// <summary>Windows can take half a minute to work out how far C can shrink.</summary>
    private static readonly TimeSpan ReadLimit = TimeSpan.FromMinutes(3);

    private sealed record DiskState(
        int Number, long DiskSize, long SystemSize, long Minimum, bool Mbr, int Partitions, bool HasBackup);

    private readonly Lock _reading = new();
    private DiskState? _state;
    private string? _error;

    public bool IsDone() => Read()?.HasBackup ?? false;
    public Msg? Blocker() => MakePlan().Problem;
    public DiskPlan? Plan() => MakePlan().Plan;

    /// <summary>Forgets the sizes read earlier; reading them is slow, so they are kept between checks.</summary>
    public void Refresh()
    {
        lock (_reading) (_state, _error) = (null, null);
    }

    // Deliberately ignores cancellation: stopping half way through could damage the disk.
    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) =>
        Task.Run(() => SplitAsAgreed(inputs.DiskPlan), CancellationToken.None);

    private ActionResult SplitAsAgreed(DiskPlan? agreed)
    {
        if (agreed is null) return new(false, new("disk.notConfirmed"));
        Refresh();
        var (plan, problem) = MakePlan();
        if (problem is not null) return new(false, problem);
        if (plan != agreed) return new(false, new("disk.changed"));
        try
        {
            var letter = Split(Read()!.Number, 'C', plan.NewSystemSize);
            return new(true, new("disk.done", letter, DiskPlan.Gb(plan.BackupSize)));
        }
        catch (InvalidOperationException e)
        {
            return new(false, new("disk.failed", e.Message));
        }
        finally
        {
            Refresh();
        }
    }

    private (DiskPlan? Plan, Msg? Problem) MakePlan() => Read() is { } disk
        ? DiskPlan.Create(new(disk.DiskSize, disk.SystemSize, disk.Minimum, disk.Mbr, disk.Partitions))
        : (null, new("disk.unreadable", _error ?? ""));

    private DiskState? Read()
    {
        lock (_reading)
        {
            if (_state is not null || _error is not null) return _state;
            try
            {
                var json = PowerShell.Run("""
                    $c = Get-Partition -DriveLetter C
                    $d = Get-Disk -Number $c.DiskNumber
                    $all = @(Get-Partition -DiskNumber $d.Number)
                    $volumes = @($all | Get-Volume -ErrorAction SilentlyContinue)
                    @{
                      number     = [int]$d.Number
                      diskSize   = [long]$d.Size
                      systemSize = [long]$c.Size
                      minimum    = [long](Get-PartitionSupportedSize -DriveLetter C).SizeMin
                      mbr        = $d.PartitionStyle -eq 'MBR'
                      partitions = $all.Count
                      hasBackup  = @($volumes | Where-Object FileSystemLabel -eq 'BackupDrive').Count -gt 0
                    } | ConvertTo-Json -Compress
                    """, ReadLimit);
                _state = JsonSerializer.Deserialize<DiskState>(json, Json.Options);
            }
            catch (Exception e) when (e is InvalidOperationException or JsonException or Win32Exception)
            {
                _error = e.Message;
            }
            return _state;
        }
    }

    /// <summary>
    /// Shrinks a partition and formats exactly the space that was freed, even when the disk has other free space.
    /// On failure the original size is restored. Returns the new drive's letter.
    /// </summary>
    public static string Split(int disk, char letter, long newSize) => PowerShell.Run($$"""
        $old = Get-Partition -DriveLetter {{letter}}
        Resize-Partition -DriveLetter {{letter}} -Size {{newSize}}
        $new = $null
        try {
          $kept = Get-Partition -DriveLetter {{letter}}
          $start = [long][Math]::Ceiling(($kept.Offset + $kept.Size) / 1MB) * 1MB
          $size = [long][Math]::Floor(($old.Offset + $old.Size - $start) / 1MB) * 1MB
          $new = New-Partition -DiskNumber {{disk}} -Offset $start -Size $size
          $new | Format-Volume -FileSystem NTFS -NewFileSystemLabel 'BackupDrive' -Confirm:$false | Out-Null
          $new | Add-PartitionAccessPath -AssignDriveLetter
          (Get-Partition -DiskNumber {{disk}} -PartitionNumber $new.PartitionNumber).DriveLetter
        } catch {
          $reason = $_
          if ($new) { $new | Remove-Partition -Confirm:$false }
          Resize-Partition -DriveLetter {{letter}} -Size $old.Size
          throw $reason
        }
        """);
}
