namespace UhbTool.Core;

/// <summary>Sizes are in bytes. MinimumSystemSize is the smallest Windows can shrink C to.</summary>
public sealed record DiskInfo(long DiskSize, long SystemSize, long MinimumSystemSize, bool IsMbr, int PartitionCount);

/// <summary>How C is split into a smaller C and a BackupDrive.</summary>
public sealed record DiskPlan(long CurrentSystemSize, long NewSystemSize, long BackupSize)
{
    private const long MiB = 1024 * 1024;
    private const long GiB = 1024 * MiB;

    /// <summary>Room Windows needs to keep updating after the split.</summary>
    private const long FreeReserve = 20 * GiB;

    private const int MaxMbrPartitions = 4;

    /// <summary>Returns a plan, or the reason there is none.</summary>
    public static (DiskPlan? Plan, Msg? Problem) Create(DiskInfo disk)
    {
        if (BackupSizeFor(disk.DiskSize) is not { } backup) return (null, new("disk.unsupportedSize", Gb(disk.DiskSize)));
        if (disk.IsMbr && disk.PartitionCount >= MaxMbrPartitions) return (null, new("disk.mbrFull"));

        var newSystemSize = disk.SystemSize - backup;
        if (newSystemSize < disk.MinimumSystemSize + FreeReserve)
        {
            var available = Math.Max(0, disk.SystemSize - disk.MinimumSystemSize - FreeReserve);
            return (null, new("disk.notEnough", Gb(backup), Gb(available)));
        }
        return (new(disk.SystemSize, newSystemSize, backup), null);
    }

    public static long Gb(long bytes) => (long)Math.Round(bytes / (double)GiB);

    /// <summary>The sizes the university uses for 256 GB, 512 GB and 1 TB disks.</summary>
    private static long? BackupSizeFor(long diskSize) => (diskSize / MiB) switch
    {
        > 128_000 and <= 256_000 => 75_100 * MiB,
        > 256_000 and <= 512_000 => 255_000 * MiB,
        > 512_000 and < 1_024_000 => 651_000 * MiB,
        _ => null,
    };
}
