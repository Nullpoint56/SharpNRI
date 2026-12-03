namespace SharpNRI.Native;

/// <summary>"displayTime" uses the CPU clock of "GetCalibratedTimestamps": QPC ticks on Windows, uptime nanoseconds on METAL, monotonic nanoseconds on VK</summary>
public partial struct PresentTiming
{
    /// <summary>the non-zero "presentId" passed to "QueuePresent"</summary>
    [NativeTypeName("uint64_t")]
    public ulong presentId;

    /// <summary>when the first pixel of the image left for the display (0 - not displayed or timing unavailable)</summary>
    [NativeTypeName("uint64_t")]
    public ulong displayTime;

    /// <summary>duration of the display refresh cycle in nanoseconds, known at the time of the query (0 - unknown)</summary>
    [NativeTypeName("uint64_t")]
    public ulong refreshDuration;

    /// <summary>the display has a variable refresh rate and "refreshDuration" is its shortest refresh cycle (false if unknown)</summary>
    [NativeTypeName("bool")]
    public byte isVariableRefresh;
}
