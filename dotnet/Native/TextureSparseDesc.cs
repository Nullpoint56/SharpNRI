namespace SharpNRI.Native;

public partial struct TextureSparseDesc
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

    /// <summary>mips "[0; standardMipNum)" are bound tile by tile</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort standardMipNum;

    /// <summary>mips "[standardMipNum; mipNum)" of each layer share "packedTileNum" tiles and must be bound together</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort packedMipNum;

    /// <summary>per layer</summary>
    [NativeTypeName("uint32_t")]
    public uint packedTileNum;
}
