namespace SharpNRI.Native;

/// <summary>The wrapper retains native objects. Release NRI views and the wrapper before resizing. WAITABLE: do not also wait on handles acquired by the application</summary>
public unsafe partial struct SwapChainD3D12Desc
{
    /// <summary>requires IDXGISwapChain3</summary>
    public IDXGISwapChain* dxgiSwapChain;

    /// <summary>does not reconfigure the swap chain</summary>
    [NativeTypeName("nri::SwapChainBits")]
    public SwapChainBits flags;
}
