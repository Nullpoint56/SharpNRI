namespace SharpNRI.Native;

public unsafe partial struct BufferTileBindingDesc
{
    [NativeTypeName("nri::Buffer *")]
    public Buffer* buffer;

    /// <summary>a multiple of "TILE_SIZE"</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>a multiple of "TILE_SIZE", or up to the end of the buffer (the last tile is bound whole), can be "WHOLE_SIZE"</summary>
    [NativeTypeName("uint64_t")]
    public ulong size;

    /// <summary>NULL unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "TILE_SIZE"; the tiles take consecutive tiles of memory</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;

    /// <summary>all tiles take the one tile of memory at "memoryOffset" (not for packed mips in more than 1 tile)</summary>
    [NativeTypeName("bool")]
    public byte singleMemoryTile;
}
