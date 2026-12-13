namespace SharpNRI.Native;

public unsafe partial struct BufferTileBindingDesc
{
    [NativeTypeName("nri::Buffer *")]
    public Buffer* buffer;

    /// <summary>a multiple of "TILE_SIZE"</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>a multiple of "TILE_SIZE", or up to the end of the buffer</summary>
    [NativeTypeName("uint64_t")]
    public ulong size;

    /// <summary>NULL unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "TILE_SIZE"</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;
}
