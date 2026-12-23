namespace SharpNRI.Native;

public unsafe partial struct LoaderBatchDesc
{
    /// <summary>destinations are not written before the fence reaches "value" ("stages" are ignored)</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* waitFence;

    [NativeTypeName("const LoaderRequestDesc *")]
    public LoaderRequestDesc* requests;

    /// <summary>must be in range [1; queuedRequestMaxNum]</summary>
    [NativeTypeName("uint32_t")]
    public uint requestNum;

    /// <summary>signaled when this and all previous batches are completed ("stages" are ignored)</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* signalFences;

    /// <summary>must be &lt;= 64</summary>
    [NativeTypeName("uint32_t")]
    public uint signalFenceNum;
}
