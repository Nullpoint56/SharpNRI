namespace SharpNRI.Native;

public unsafe partial struct BindTilesDesc
{
    /// <summary>"stages" are ignored</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* waitFences;

    [NativeTypeName("uint32_t")]
    public uint waitFenceNum;

    [NativeTypeName("const BufferTileBindingDesc *")]
    public BufferTileBindingDesc* buffers;

    [NativeTypeName("uint32_t")]
    public uint bufferNum;

    [NativeTypeName("const TextureTileBindingDesc *")]
    public TextureTileBindingDesc* textures;

    [NativeTypeName("uint32_t")]
    public uint textureNum;

    /// <summary>"stages" are ignored</summary>
    [NativeTypeName("const FenceSubmitDesc *")]
    public FenceSubmitDesc* signalFences;

    [NativeTypeName("uint32_t")]
    public uint signalFenceNum;
}
