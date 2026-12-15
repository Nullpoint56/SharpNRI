namespace SharpNRI.Native;

/// <summary>VK: supports multiple low latency swap chains. Set "QueueSubmitDesc::swapChain" to associate submissions with the right swap chain. Use the same nonzero "presentId" for the frame's latency calls, "QueueSubmit" and "QueuePresent". Thread-safe</summary>
public unsafe partial struct LowLatencyInterface
{
    [NativeTypeName("Result (*)(SwapChain &, const LatencySleepMode &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, LatencySleepMode*, Result> SetLatencySleepMode;

    [NativeTypeName("Result (*)(SwapChain &, uint64_t, LatencyMarker) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, ulong, LatencyMarker, Result> SetLatencyMarker;

    /// <summary>call once before "INPUT_SAMPLE"</summary>
    [NativeTypeName("Result (*)(SwapChain &, uint64_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, ulong, Result> LatencySleep;

    [NativeTypeName("Result (*)(const SwapChain &, LatencyReport &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, LatencyReport*, Result> GetLatencyReport;
}
