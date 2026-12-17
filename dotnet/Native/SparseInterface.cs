namespace SharpNRI.Native;

/// <summary>Requires "tiers.sparseResources != 0" Threadsafe: yes, except "QueueBindSparseMemory" - no (as with "QueueSubmit")</summary>
public unsafe partial struct SparseInterface
{
    /// <summary>Create</summary>
    [NativeTypeName("Result (*)(Device &, const BufferDesc &, Buffer *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, BufferDesc*, Buffer**, Result> CreateSparseBuffer;

    [NativeTypeName("Result (*)(Device &, const TextureDesc &, Texture *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, TextureDesc*, Texture**, Result> CreateSparseTexture;

    /// <summary>Get memory requirements for sparse resources in "DEVICE" memory</summary>
    [NativeTypeName("void (*)(const Buffer &, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Buffer*, MemoryDesc*, void> GetSparseBufferMemoryDesc;

    [NativeTypeName("void (*)(const Texture &, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, MemoryDesc*, void> GetSparseTextureMemoryDesc;

    [NativeTypeName("void (*)(const Texture &, TextureSparseDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, TextureSparseDesc*, void> GetTextureSparseDesc;

    /// <summary>Bind tiles on a "GRAPHICS" queue; "COMPUTE" / "COPY" support is reported by "features.sparseBindingOnCompute" / "features.sparseBindingOnCopy". Bind each tile at most once per call. Use "waitFences" to finish work using the old mappings, and make work using the new mappings wait for "signalFences". VK: "QueueSubmit" on the same queue does not order these bindings; fences are still required. D3D12: group consecutive bindings of the same resource to the same memory to reduce costly "UpdateTileMappings" calls</summary>
    [NativeTypeName("Result (*)(Queue &, const BindSparseMemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Queue*, BindSparseMemoryDesc*, Result> QueueBindSparseMemory;
}
