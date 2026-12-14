namespace SharpNRI.Native;

public partial struct TextureTilingDesc
{
    /// <summary>in texels (may be 0 if all mips are packed)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileWidth;

    /// <summary>in texels (may be 0 if all mips are packed)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileHeight;

    /// <summary>in texels (may be 0 if all mips are packed)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileDepth;

    /// <summary>mips "[0; standardMipNum)" are bound by regions, tile by tile</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort standardMipNum;

    /// <summary>mips "[standardMipNum; mipNum)" of a layer are packed into "packedTileNum" tiles, bound together</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort packedMipNum;

    /// <summary>per layer</summary>
    [NativeTypeName("uint32_t")]
    public uint packedTileNum;
}
