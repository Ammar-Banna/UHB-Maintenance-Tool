namespace UhbTool.Core;

/// <summary>Sizes are in bytes. MinimumSystemSize is the smallest Windows can shrink C to.</summary>
public sealed record DiskInfo(long DiskSize, long SystemSize, long MinimumSystemSize, bool IsMbr, int PartitionCount, bool HasBackupVolume);

public sealed record DiskPlan(long CurrentSystemSize, long NewSystemSize, long BackupSize)
{
    private const long MiB = 1024 * 1024;
    /// <summary>Room Windows needs to keep updating after the split.</summary>
    private const long FreeReserve = 20L * 1024 * MiB;

    /// <summary>Returns a plan, or the reason there is none.</summary>
    public static (DiskPlan? Plan, Msg? Problem) Create(DiskInfo disk)
    {
        long? backupMiB = (disk.DiskSize / MiB) switch
        {
            > 128_000 and <= 256_000 => 75_100,
            > 256_000 and <= 512_000 => 255_000,
            > 512_000 and < 1_024_000 => 651_000,
            _ => null,
        };
        if (backupMiB is null) return (null, new("disk.unsupportedSize", Gb(disk.DiskSize)));
        if (disk is { IsMbr: true, PartitionCount: >= 4 }) return (null, new("disk.mbrFull"));

        var backup = backupMiB.Value * MiB;
        var remaining = disk.SystemSize - backup;
        if (remaining < disk.MinimumSystemSize + FreeReserve)
            return (null, new("disk.notEnough", Gb(backup), Gb(Math.Max(0, disk.SystemSize - disk.MinimumSystemSize - FreeReserve))));
        return (new(disk.SystemSize, remaining, backup), null);
    }

    public static long Gb(long bytes) => (long)Math.Round(bytes / (1024.0 * MiB));
}
