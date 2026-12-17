namespace SharpNRI.Native;

/// <summary>Multi-planar and combined depth/stencil formats require a single plane in "dstRegion.planes". D3D11: multi-planar formats and depth-stencil attachments are unsupported; combined depth/stencil aspects cannot be uploaded individually. WGPU: depth uploads require "D16_UNORM"</summary>
public unsafe partial struct StreamTextureDataDesc
{
    /// <summary>Data to upload</summary>
    [NativeTypeName("const void *")]
    public void* data;

    /// <summary>0 means tightly packed rows</summary>
    [NativeTypeName("uint32_t")]
    public uint dataRowPitch;

    /// <summary>0 means effective row pitch * number of texel-block rows</summary>
    [NativeTypeName("uint32_t")]
    public uint dataSlicePitch;

    /// <summary>Destination</summary>
    [NativeTypeName("nri::StreamerCopyBatch")]
    public ulong copyBatch;

    [NativeTypeName("nri::Texture *")]
    public Texture* dstTexture;

    [NativeTypeName("nri::TextureRegionDesc")]
    public TextureRegionDesc dstRegion;
}
