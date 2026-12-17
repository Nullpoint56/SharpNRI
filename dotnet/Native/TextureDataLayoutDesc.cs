namespace SharpNRI.Native;

/// <summary>D3D12: if "memoryAlignment.uploadBufferTextureRow = 1", "offset" and "rowPitch" must still be aligned to the copied format's texel block size</summary>
public partial struct TextureDataLayoutDesc
{
    /// <summary>multiple of "memoryAlignment.uploadBufferTextureSlice" (WGPU: also align to the texel block size, or 4 bytes for depth/stencil)</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>must be a multiple of "memoryAlignment.uploadBufferTextureRow"</summary>
    [NativeTypeName("uint32_t")]
    public uint rowPitch;

    /// <summary>must be a multiple of "memoryAlignment.uploadBufferTextureSlice"</summary>
    [NativeTypeName("uint32_t")]
    public uint slicePitch;
}
