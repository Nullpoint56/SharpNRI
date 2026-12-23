namespace SharpNRI.Native;

/// <summary>For "CmdCopyTexture", multi-planar regions must select one plane, with coordinates and extents in that plane's texels. D3D11: multi-planar regional copies are unsupported, use whole-resource copies Compressed formats: regions must start at a block boundary and end at a block boundary or mip edge (VK: must not exceed the mip)</summary>
public partial struct TextureRegionDesc
{
    [NativeTypeName("nri::Dim_t")]
    public ushort x;

    [NativeTypeName("nri::Dim_t")]
    public ushort y;

    [NativeTypeName("nri::Dim_t")]
    public ushort z;

    /// <summary>can be "WHOLE_SIZE" (mip)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort width;

    /// <summary>can be "WHOLE_SIZE" (mip)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort height;

    /// <summary>can be "WHOLE_SIZE" (mip)</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort depth;

    [NativeTypeName("nri::Dim_t")]
    public ushort mipOffset;

    [NativeTypeName("nri::Dim_t")]
    public ushort layerOffset;

    [NativeTypeName("nri::PlaneBits")]
    public PlaneBits planes;
}
