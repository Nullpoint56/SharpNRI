namespace SharpNRI.Native;

public unsafe partial struct TextureTileBindingDesc
{
    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    /// <summary>in texels of the layer "layerOffset", a multiple of the tile size or up to the edge of the mip; a packed mip binds all packed mips of the layer ("x", "y", "z" and sizes are ignored)</summary>
    [NativeTypeName("nri::TextureRegionDesc")]
    public TextureRegionDesc region;

    /// <summary>NULL unbinds</summary>
    [NativeTypeName("nri::Memory *")]
    public Memory* memory;

    /// <summary>a multiple of "TILE_SIZE"; the tiles take consecutive tiles of memory (a region: in "x", "y", "z" order)</summary>
    [NativeTypeName("uint64_t")]
    public ulong memoryOffset;

    /// <summary>all tiles take the one tile of memory at "memoryOffset" (not for packed mips in more than 1 tile)</summary>
    [NativeTypeName("bool")]
    public byte singleMemoryTile;
}
