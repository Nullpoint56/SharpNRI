namespace SharpNRI.Native;

public unsafe partial struct BindSparseMemoryDesc
{
    /// <summary>"stages" are ignored</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* waitFences;

    [NativeTypeName("uint32_t")]
    public uint waitFenceNum;

    [NativeTypeName("const BindSparseBufferMemoryDesc *")]
    public BindSparseBufferMemoryDesc* buffers;

    [NativeTypeName("uint32_t")]
    public uint bufferNum;

    [NativeTypeName("const BindSparseTextureMemoryDesc *")]
    public BindSparseTextureMemoryDesc* textures;

    [NativeTypeName("uint32_t")]
    public uint textureNum;

    /// <summary>"stages" are ignored</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* signalFences;

    [NativeTypeName("uint32_t")]
    public uint signalFenceNum;
}
