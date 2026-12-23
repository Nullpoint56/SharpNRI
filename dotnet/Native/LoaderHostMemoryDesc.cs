namespace SharpNRI.Native;

public unsafe partial struct LoaderHostMemoryDesc
{
    /// <summary>must be valid until the batch completes</summary>
    public void* data;

    [NativeTypeName("uint32_t")]
    public uint size;
}
