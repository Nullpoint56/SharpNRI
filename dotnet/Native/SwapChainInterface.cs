namespace SharpNRI.Native;

/// <summary>Threadsafe: yes</summary>
public unsafe partial struct SwapChainInterface
{
    [NativeTypeName("Result (*)(Device &, const SwapChainDesc &, SwapChain *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, SwapChainDesc*, SwapChain**, Result> CreateSwapChain;

    [NativeTypeName("void (*)(SwapChain *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, void> DestroySwapChain;

    [NativeTypeName("Texture *const *(*)(const SwapChain &, uint32_t &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, uint*, Texture**> GetSwapChainTextures;

    /// <summary>Returns "FAILURE" if swap chain's window is outside of all monitors</summary>
    [NativeTypeName("Result (*)(SwapChain &, DisplayDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, DisplayDesc*, Result> GetDisplayDesc;

    /// <summary>Create "acquireSemaphore" with "SWAPCHAIN_SEMAPHORE" as its initial value (D3D12/D3D11/WGPU: ignores this semaphore). VK/WGPU: may return "OUT_OF_DATE". WGPU: on "NOT_READY", skip the frame, process window events and retry with the same swap chain</summary>
    [NativeTypeName("Result (*)(SwapChain &, Fence &, uint32_t &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, Fence*, uint*, Result> AcquireNextTexture;

    /// <summary>"presentId" must identify a previously queued presentation. Call once immediately before input sampling</summary>
    [NativeTypeName("Result (*)(SwapChain &, uint64_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, ulong, Result> WaitForPresent;

    /// <summary>Use a non-zero "presentId" to track a frame, or 0 for an untracked presentation Non-zero "presentId" values must strictly increase across frames for each swap chain, i.e. gaps are allowed Create "releaseSemaphore" with "SWAPCHAIN_SEMAPHORE" as its initial value (D3D12/D3D11: ignores this semaphore)</summary>
    [NativeTypeName("Result (*)(SwapChain &, Fence &, uint64_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, Fence*, ulong, Result> QueuePresent;

    /// <summary>Native object (IDXGISwapChain for D3D, VkSwapchainKHR for VK, CAMetalLayer* for METAL, WGPUSurface for WGPU)</summary>
    [NativeTypeName("uint64_t (*)(const SwapChain *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, ulong> GetSwapChainNativeObject;

    /// <summary>Returns newly available timings in presentation order without waiting "presentTimingNum" - in: "presentTimings" capacity, out: number of returned timings Timing storage is finite: poll regularly; presentations can be omitted when storage is full D3D12: reports the most recently displayed presentation only. METAL: refresh duration and variable-refresh status are unknown</summary>
    [NativeTypeName("Result (*)(SwapChain &, PresentTiming *, uint32_t &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, PresentTiming*, uint*, Result> GetPresentTimings;

    /// <summary>Returns "SUCCESS" if at least one field is known, or "UNSUPPORTED" if all fields are unknown. macOS window queries require the main thread and a layer associated with a window. X11 window queries require Xlib thread support when the display connection is shared across threads</summary>
    [NativeTypeName("Result (*)(SwapChain &, DisplayRefreshInfo &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SwapChain*, DisplayRefreshInfo*, Result> GetDisplayRefreshInfo;
}
