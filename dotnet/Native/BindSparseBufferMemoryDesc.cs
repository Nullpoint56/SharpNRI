namespace SharpNRI.Native;

public unsafe partial struct BindSparseBufferMemoryDesc
{
    [NativeTypeName("nri::Buffer *")]
    public Buffer* buffer;

    /// <summary>in the buffer, a multiple of "SPARSE_TILE_SIZE"</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>a multiple of "SPARSE_TILE_SIZE" or the remaining bytes in the buffer; can be "WHOLE_SIZE" (the last tile is always bound whole)</summary>
    [NativeTypeName("uint64_t")]
    public ulong size;

    /// <summary>"NULL" unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "SPARSE_TILE_SIZE"; tiles use consecutive memory tiles starting here</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;

    /// <summary>bind every tile to the same memory tile at "memoryOffset"</summary>
    [NativeTypeName("bool")]
    public byte singleMemoryTile;
}
