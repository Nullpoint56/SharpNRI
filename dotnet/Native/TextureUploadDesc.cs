namespace SharpNRI.Native;

/// <summary>D3D11: data uploads cannot target multi-planar formats, combined depth/stencil formats or depth-stencil attachments. WGPU: depth data uploads require "D16_UNORM"</summary>
public unsafe partial struct TextureUploadDesc
{
    /// <summary>if provided, must include ALL subresources = layerNum * mipNum</summary>
    [NativeTypeName("const TextureSubresourceUploadDesc *")]
    public TextureSubresourceUploadDesc* subresources;

    [NativeTypeName("nri::Texture *")]
    public Texture* texture;

    [NativeTypeName("nri::AccessLayoutStage")]
    public AccessLayoutStage after;

    /// <summary>planes to upload and transition (data uploads require one plane for multi-planar or combined depth/stencil formats)</summary>
    [NativeTypeName("nri::PlaneBits")]
    public PlaneBits planes;
}
