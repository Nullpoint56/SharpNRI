namespace SharpNRI.Native;

public partial struct TextureTilingDesc
{
    /// <summary>in texels</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileWidth;

    /// <summary>in texels</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileHeight;

    /// <summary>in texels</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort tileDepth;

    /// <summary>mips "[0; standardMipNum)" are bound by regions, tile by tile</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort standardMipNum;

    /// <summary>mips "[standardMipNum; mipNum)" are packed into "packedTileNum" tiles, bound together</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort packedMipNum;

    [NativeTypeName("uint32_t")]
    public uint packedTileNum;
}
