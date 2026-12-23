namespace SharpNRI.Native;

public unsafe partial struct LoaderBufferDesc
{
    [NativeTypeName("nri::Buffer *")]
    public Buffer* buffer;

    /// <summary>WGPU: must be a multiple of 4</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>WGPU: must be a multiple of 4</summary>
    [NativeTypeName("uint32_t")]
    public uint size;
}
