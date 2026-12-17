namespace SharpNRI.Native;

/// <summary>Threadsafe: yes</summary>
public unsafe partial struct LegacyInterface
{
    /// <summary>Resources and memory (VK style) - functions available on all backends (VK: doesn't require "maintenance4") - create a resource (buffer, texture, acceleration structure or micromap) - use "Get[Resource]MemoryDesc" to get "MemoryDesc" ("usage" and "MemoryLocation" affect returned "MemoryType") - (optional) group returned "MemoryDesc"s by "MemoryType", but don't group if "mustBeDedicated = true" - (optional) sort returned "MemoryDesc"s by alignment - call "CoreInterface::AllocateMemory" (even if "mustBeDedicated = true") - call "Bind[Resource]Memory" to bind resources to "Memory" objects - (optional) "CalculateAllocationNumber" and "AllocateAndBindMemory" simplify this process</summary>
    [NativeTypeName("Result (*)(Device &, const BufferDesc &, Buffer *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, BufferDesc*, Buffer**, Result> CreateBuffer;

    [NativeTypeName("Result (*)(Device &, const TextureDesc &, Texture *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, TextureDesc*, Texture**, Result> CreateTexture;

    [NativeTypeName("Result (*)(Device &, const AccelerationStructureDesc &, AccelerationStructure *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, AccelerationStructureDesc*, AccelerationStructure**, Result> CreateAccelerationStructure;

    [NativeTypeName("Result (*)(Device &, const MicromapDesc &, Micromap *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, MicromapDesc*, Micromap**, Result> CreateMicromap;

    [NativeTypeName("void (*)(const Buffer &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Buffer*, MemoryLocation, MemoryDesc*, void> GetBufferMemoryDesc;

    [NativeTypeName("void (*)(const Texture &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, MemoryLocation, MemoryDesc*, void> GetTextureMemoryDesc;

    [NativeTypeName("void (*)(const AccelerationStructure &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<AccelerationStructure*, MemoryLocation, MemoryDesc*, void> GetAccelerationStructureMemoryDesc;

    [NativeTypeName("void (*)(const Micromap &, MemoryLocation, MemoryDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Micromap*, MemoryLocation, MemoryDesc*, void> GetMicromapMemoryDesc;

    [NativeTypeName("Result (*)(const BindBufferMemoryDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<BindBufferMemoryDesc*, uint, Result> BindBufferMemory;

    [NativeTypeName("Result (*)(const BindTextureMemoryDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<BindTextureMemoryDesc*, uint, Result> BindTextureMemory;

    [NativeTypeName("Result (*)(const BindAccelerationStructureMemoryDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<BindAccelerationStructureMemoryDesc*, uint, Result> BindAccelerationStructureMemory;

    [NativeTypeName("Result (*)(const BindMicromapMemoryDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<BindMicromapMemoryDesc*, uint, Result> BindMicromapMemory;

    /// <summary>Optimized memory allocation for a group of resources without bound memory</summary>
    [NativeTypeName("uint32_t (*)(const Device &, const ResourceGroupDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, ResourceGroupDesc*, uint> CalculateAllocationNumber;

    /// <summary>Allocation failure frees allocated memory and nulls its output handles. Binding failure keeps allocations and partial bindings. Destroy grouped resources before freeing allocations "allocations" must have entries &gt;= returned by "CalculateAllocationNumber"</summary>
    [NativeTypeName("Result (*)(Device &, const ResourceGroupDesc &, Memory **) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, ResourceGroupDesc*, Memory**, Result> AllocateAndBindMemory;
}
