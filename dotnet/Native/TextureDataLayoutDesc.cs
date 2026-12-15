namespace SharpNRI.Native;

public partial struct TextureDataLayoutDesc
{
    /// <summary>multiple of "memoryAlignment.uploadBufferTextureSlice" (WGPU: also align to the texel block size, or 4 bytes for depth/stencil)</summary>
    [NativeTypeName("uint64_t")]
    public ulong offset;

    /// <summary>must be a multiple of "uploadBufferTextureRowAlignment"</summary>
    [NativeTypeName("uint32_t")]
    public uint rowPitch;

    /// <summary>must be a multiple of "uploadBufferTextureSliceAlignment"</summary>
    [NativeTypeName("uint32_t")]
    public uint slicePitch;
}
