/// <summary>Tests that change the device. They run only on a throwaway machine that sets UHB_DEVICE_TESTS=1.</summary>
public sealed class DeviceFactAttribute : FactAttribute
{
    public DeviceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("UHB_DEVICE_TESTS") != "1") Skip = "Changes the device; set UHB_DEVICE_TESTS=1 on a disposable machine.";
    }
}
