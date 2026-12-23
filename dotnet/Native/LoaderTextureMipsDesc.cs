namespace SharpNRI.Native;

public unsafe partial struct LoaderTextureMipsDesc
{
    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    [NativeTypeName("nri::Dim_t")]
    public ushort mipOffset;

    /// <summary>can be "REMAINING"</summary>
    [NativeTypeName("nri::Dim_t")]
    public ushort mipNum;

    [NativeTypeName("nri::Dim_t")]
    public ushort layerOffset;
}
