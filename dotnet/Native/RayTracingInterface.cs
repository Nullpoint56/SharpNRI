namespace SharpNRI.Native;

/// <summary>Requires "tiers.rayTracing != 0" Threadsafe: yes</summary>
public unsafe partial struct RayTracingInterface
{
    /// <summary>Create</summary>
    [NativeTypeName("Result (*)(Device &, const RayTracingPipelineDesc &, Pipeline *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, RayTracingPipelineDesc*, Pipeline**, Result> CreateRayTracingPipeline;

    [NativeTypeName("Result (*)(const AccelerationStructure &, Descriptor *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, Descriptor**, Result> CreateAccelerationStructureDescriptor;

    /// <summary>Get</summary>
    [NativeTypeName("uint64_t (*)(const AccelerationStructure &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, ulong> GetAccelerationStructureHandle;

    [NativeTypeName("uint64_t (*)(const AccelerationStructure &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, ulong> GetAccelerationStructureUpdateScratchBufferSize;

    [NativeTypeName("uint64_t (*)(const AccelerationStructure &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, ulong> GetAccelerationStructureBuildScratchBufferSize;

    [NativeTypeName("uint64_t (*)(const Micromap &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Micromap*, ulong> GetMicromapBuildScratchBufferSize;

    /// <summary>For barriers</summary>
    [NativeTypeName("Buffer *(*)(const AccelerationStructure &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, Buffer*> GetAccelerationStructureBuffer;

    [NativeTypeName("Buffer *(*)(const Micromap &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Micromap*, Buffer*> GetMicromapBuffer;

    /// <summary>Destroy</summary>
    [NativeTypeName("void (*)(AccelerationStructure *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, void> DestroyAccelerationStructure;

    [NativeTypeName("void (*)(Micromap *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Micromap*, void> DestroyMicromap;

    /// <summary>Resources and memory (D3D12 style, see "NRILegacy.h" for VK style) requires "features.getMemoryDesc2"</summary>
    [NativeTypeName("void (*)(const Device &, const AccelerationStructureDesc &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, AccelerationStructureDesc*, MemoryLocation, MemoryDesc*, void> GetAccelerationStructureMemoryDesc2;

    /// <summary>requires "features.getMemoryDesc2"</summary>
    [NativeTypeName("void (*)(const Device &, const MicromapDesc &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, MicromapDesc*, MemoryLocation, MemoryDesc*, void> GetMicromapMemoryDesc2;

    [NativeTypeName("Result (*)(Device &, MemoryLocation, float, const AccelerationStructureDesc &, AccelerationStructure *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, MemoryLocation, float, AccelerationStructureDesc*, AccelerationStructure**, Result> CreateCommittedAccelerationStructure;

    [NativeTypeName("Result (*)(Device &, MemoryLocation, float, const MicromapDesc &, Micromap *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, MemoryLocation, float, MicromapDesc*, Micromap**, Result> CreateCommittedMicromap;

    [NativeTypeName("Result (*)(Device &, Memory *, uint64_t, const AccelerationStructureDesc &, AccelerationStructure *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, Memory*, ulong, AccelerationStructureDesc*, AccelerationStructure**, Result> CreatePlacedAccelerationStructure;

    [NativeTypeName("Result (*)(Device &, Memory *, uint64_t, const MicromapDesc &, Micromap *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, Memory*, ulong, MicromapDesc*, Micromap**, Result> CreatePlacedMicromap;

    /// <summary>(HOST) Writes shader group identifiers to "dst", spaced by "dstStride"; all other bytes are preserved. "dstStride" must be &gt;= "shaderStage.rayTracing.shaderGroupIdentifierSize". "dst" size must be &gt;= "shaderGroupNum * dstStride" bytes</summary>
    [NativeTypeName("Result (*)(const Pipeline &, uint32_t, uint32_t, uint32_t, void *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Pipeline*, uint, uint, uint, void*, Result> WriteShaderGroupIdentifiers;

    /// <summary>(HOST) Uses only record counts and "recordDataSize"; offsets are relative to an aligned buffer offset</summary>
    [NativeTypeName("Result (*)(const Device &, const ShaderBindingTableDesc &, ShaderBindingTableLayout &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, ShaderBindingTableDesc*, ShaderBindingTableLayout*, Result> GetShaderBindingTableLayout;

    /// <summary>(HOST) Writes identifiers and provided data; all other bytes are preserved. Inputs must not overlap "dst"</summary>
    [NativeTypeName("Result (*)(const Pipeline &, const ShaderBindingTableDesc &, uint64_t, void *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Pipeline*, ShaderBindingTableDesc*, ulong, void*, Result> WriteShaderBindingTable;

    /// <summary>Command buffer { Micromap</summary>
    [NativeTypeName("void (*)(CommandBuffer &, const BuildMicromapDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, BuildMicromapDesc*, uint, void> CmdBuildMicromaps;

    [NativeTypeName("void (*)(CommandBuffer &, const Micromap *const *, uint32_t, QueryPool &, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, Micromap**, uint, QueryPool*, uint, void> CmdWriteMicromapSizes;

    [NativeTypeName("void (*)(CommandBuffer &, Micromap &, const Micromap &, CopyMode) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, Micromap*, Micromap*, CopyMode, void> CmdCopyMicromap;

    /// <summary>Acceleration structure</summary>
    [NativeTypeName("void (*)(CommandBuffer &, const BuildTopLevelAccelerationStructureDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, BuildTopLevelAccelerationStructureDesc*, uint, void> CmdBuildTopLevelAccelerationStructures;

    [NativeTypeName("void (*)(CommandBuffer &, const BuildBottomLevelAccelerationStructureDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, BuildBottomLevelAccelerationStructureDesc*, uint, void> CmdBuildBottomLevelAccelerationStructures;

    [NativeTypeName("void (*)(CommandBuffer &, const AccelerationStructure *const *, uint32_t, QueryPool &, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, AccelerationStructure**, uint, QueryPool*, uint, void> CmdWriteAccelerationStructureSizes;

    [NativeTypeName("void (*)(CommandBuffer &, AccelerationStructure &, const AccelerationStructure &, CopyMode) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, AccelerationStructure*, AccelerationStructure*, CopyMode, void> CmdCopyAccelerationStructure;

    /// <summary>Ray tracing</summary>
    [NativeTypeName("void (*)(CommandBuffer &, const DispatchRaysDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, DispatchRaysDesc*, void> CmdDispatchRays;

    /// <summary>buffer contains "DispatchRaysIndirectDesc" commands</summary>
    [NativeTypeName("void (*)(CommandBuffer &, const Buffer &, uint64_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, Buffer*, ulong, void> CmdDispatchRaysIndirect;

    /// <summary>Native object ID3D12Resource* or VkAccelerationStructureKHR</summary>
    [NativeTypeName("uint64_t (*)(const AccelerationStructure *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, ulong> GetAccelerationStructureNativeObject;

    /// <summary>ID3D12Resource* or VkMicromapEXT</summary>
    [NativeTypeName("uint64_t (*)(const Micromap *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Micromap*, ulong> GetMicromapNativeObject;
}
