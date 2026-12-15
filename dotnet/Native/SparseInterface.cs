namespace SharpNRI.Native;

/// <summary>Available if "nriGetInterface" succeeds (requires "tiers.sparseResources != 0"). Threadsafe: "GetTextureSparseDesc" - yes, "QueueBindSparseMemory" - no (as with "QueueSubmit")</summary>
public unsafe partial struct SparseInterface
{
    [NativeTypeName("void (*)(const Texture &, TextureSparseDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, TextureSparseDesc*, void> GetTextureSparseDesc;

    /// <summary>Bind tiles on a "GRAPHICS" queue; "COMPUTE" / "COPY" support is reported by "features.sparseBindingOnCompute" / "features.sparseBindingOnCopy". Bind each tile at most once per call. Use "waitFences" to finish work using the old mappings, and make work using the new mappings wait for "signalFences". VK: "QueueSubmit" on the same queue does not order these bindings; fences are still required. D3D12: group consecutive bindings of the same resource to the same memory to reduce costly "UpdateTileMappings" calls</summary>
    [NativeTypeName("Result (*)(Queue &, const BindSparseMemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Queue*, BindSparseMemoryDesc*, Result> QueueBindSparseMemory;
}
