namespace SharpNRI.Native;

/// <summary>The wrapper borrows native objects. Release NRI views and the wrapper before replacing those objects. WAITABLE requires presentId2, presentWait2, surface support, "VK_SWAPCHAIN_CREATE_PRESENT_ID_2_BIT_KHR" and "VK_SWAPCHAIN_CREATE_PRESENT_WAIT_2_BIT_KHR". ALLOW_LOW_LATENCY requires presentId2, surface support, "VK_SWAPCHAIN_CREATE_PRESENT_ID_2_BIT_KHR" and latencyModeEnable at creation. PRESENT_TIMING is unsupported for wrapped swap chains</summary>
public unsafe partial struct SwapChainVKDesc
{
    [NativeTypeName("VKNonDispatchableHandle")]
    public ulong vkSwapChain;

    /// <summary>GRAPHICS or COMPUTE (requires "features.presentFromCompute")</summary>
    [NativeTypeName("const Queue *")]
    public Queue* queue;

    [NativeTypeName("VKEnum")]
    public int vkFormat;

    [NativeTypeName("VKFlags")]
    public uint vkImageUsageFlags;

    [NativeTypeName("nri::Dim_t")]
    public ushort width;

    [NativeTypeName("nri::Dim_t")]
    public ushort height;

    [NativeTypeName("nri::Dim_t")]
    public ushort layerNum;

    /// <summary>must match native creation; does not reconfigure the swap chain</summary>
    [NativeTypeName("nri::SwapChainBits")]
    public SwapChainBits flags;

    /// <summary>used by "GetDisplayDesc" and "GetDisplayRefreshInfo"</summary>
    [NativeTypeName("nri::WindowsWindow")]
    public WindowsWindow window;
}
