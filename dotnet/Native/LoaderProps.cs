namespace SharpNRI.Native;

public partial struct LoaderProps
{
    /// <summary>also the maximum size of a request before and after decompression</summary>
    [NativeTypeName("uint32_t")]
    public uint stagingBufferSize;

    [NativeTypeName("uint32_t")]
    public uint queuedRequestMaxNum;
}
