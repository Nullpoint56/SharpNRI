namespace SharpNRI.Native;

public unsafe partial struct LoaderDesc
{
    /// <summary>executes copies and decompression, must be "GRAPHICS" or "COMPUTE" (D3D12: ignored, can be NULL)</summary>
    [NativeTypeName("nri::Queue *")]
    public Queue* queue;

    /// <summary>of all requests</summary>
    [NativeTypeName("nri::LoaderSource")]
    public LoaderSource source;

    [NativeTypeName("nri::LoaderPriority")]
    public LoaderPriority priority;

    /// <summary>desired, use "GetLoaderDecompressionPath" to query the real one</summary>
    [NativeTypeName("nri::LoaderDecompression")]
    public LoaderDecompression decompression;

    /// <summary>number of requests "in-flight", must be in range [1; 4032]</summary>
    [NativeTypeName("uint32_t")]
    public uint queuedRequestMaxNum;

    /// <summary>desired, use "GetLoaderProps" to query the real one (0 - 32 MB). D3D12: shared by all loaders in the process, can be changed only if there are no loaders and no open files ("WARNING" is reported otherwise)</summary>
    [NativeTypeName("uint32_t")]
    public uint stagingBufferSize;

    /// <summary>decompress on the CPU in "DecompressLoaderRequest" instead of "UpdateLoader" (needs up to "stagingBufferSize" bytes of host memory). D3D12: used only for "LoaderDecompression::CPU", should be the same for all such loaders in the process</summary>
    [NativeTypeName("bool")]
    public byte enableManualDecompression;
}
