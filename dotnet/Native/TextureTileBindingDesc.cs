namespace SharpNRI.Native;

public unsafe partial struct TextureTileBindingDesc
{
    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    /// <summary>in texels, a multiple of the tile size or up to the edge of the mip; a packed mip binds all packed mips ("x", "y", "z" and sizes are ignored)</summary>
    [NativeTypeName("nri::TextureRegionDesc")]
    public TextureRegionDesc region;

    /// <summary>NULL unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "TILE_SIZE"; the tiles of a region take consecutive tiles of memory</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;
}
