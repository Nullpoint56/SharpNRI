namespace SharpNRI.Native;

public unsafe partial struct BindSparseTextureMemoryDesc
{
    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    /// <summary>in texels within the selected mip and array layer; starts at a tile boundary and ends at a tile boundary or mip edge. A packed mip binds all packed mips of that layer; "x", "y", "z" and sizes are ignored</summary>
    [NativeTypeName("nri::TextureRegionDesc")]
    public TextureRegionDesc region;

    /// <summary>"NULL" unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "SPARSE_TILE_SIZE"; tiles use consecutive memory tiles in "x", then "y", then "z" order</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;

    /// <summary>bind every tile to the same memory tile at "memoryOffset"; packed mips must fit in one tile</summary>
    [NativeTypeName("bool")]
    public byte singleMemoryTile;
}
