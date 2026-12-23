namespace SharpNRI.Native;

public unsafe partial struct LoaderTextureRegionDesc
{
    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    /// <summary>"SPARSE_TEXTURE_TILES": must start at a tile boundary and end at a tile boundary or mip edge</summary>
    [NativeTypeName("nri::TextureRegionDesc")]
    public TextureRegionDesc region;
}
