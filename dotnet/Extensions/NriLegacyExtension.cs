// L3 — the Legacy extension (NRILegacy.h).
//
// The Vulkan-style resource workflow NRI moved out of its core and ray tracing interfaces in v193:
// create a buffer, texture, acceleration structure or micromap without memory, query its memory
// requirements, allocate memory and bind the resource into it, or let AllocateAndBindMemory group
// unbound resources into as few allocations as it can. Committed and placed creation stay in the
// core (NriDevice) and ray tracing interfaces. Available on every backend.
//
// Each bound resource holds its memory: the memory refuses disposal until the resource is disposed
// (NriMemory). The allocations of one AllocateAndBindMemory call share one count, since NRI does not
// say which resource went into which allocation.

using SharpNRI.Interop;
using SharpNRI.Native;

namespace SharpNRI;

/// <summary>NRI's <c>LegacyInterface</c>. Acquire through <see cref="NriDevice.Legacy"/>.</summary>
public sealed unsafe class NriLegacyExtension
{
    internal readonly LegacyInterface Table;

    internal NriLegacyExtension(NriDevice device, in LegacyInterface table)
    {
        Device = device;
        Table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriLegacyExtension? extension)
    {
        if (InterfaceTable.TryAcquire<LegacyInterface>(device.Raw, "LegacyInterface", out var table))
        {
            extension = new NriLegacyExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    // ---------------------------------------------------------------- create

    /// <summary>An unbound buffer. Bind it with <see cref="BindBufferMemory(NriBuffer, NriMemory, ulong)"/> before use.</summary>
    public NriBuffer CreateBuffer(in BufferDesc desc)
    {
        Native.Buffer* handle = null;
        fixed (BufferDesc* p = &desc) NriException.Check(Table.CreateBuffer(Device.Raw, p, &handle), "CreateBuffer");
        return new NriBuffer(Device, handle);
    }

    /// <summary>An unbound texture. Bind it with <see cref="BindTextureMemory(NriTexture, NriMemory, ulong)"/> before use.</summary>
    public NriTexture CreateTexture(in TextureDesc desc)
    {
        Texture* handle = null;
        fixed (TextureDesc* p = &desc) NriException.Check(Table.CreateTexture(Device.Raw, p, &handle), "CreateTexture");
        return new NriTexture(Device, handle);
    }

    /// <summary>An unbound acceleration structure (needs the RayTracing extension). Bind it with <see cref="BindAccelerationStructureMemory(NriAccelerationStructure, NriMemory, ulong)"/>.</summary>
    public NriAccelerationStructure CreateAccelerationStructure(NriAccelerationStructureDesc desc)
    {
        var rayTracing = Device.RayTracing;
        using var native = new NriRayTracingExtension.AccelerationStructureDescNative(desc);
        AccelerationStructure* handle = null;
        NriException.Check(Table.CreateAccelerationStructure(Device.Raw, native.Pointer, &handle), "CreateAccelerationStructure");
        return new NriAccelerationStructure(rayTracing, handle, desc.Type);
    }

    /// <summary>An unbound micromap (needs the RayTracing extension). Bind it with <see cref="BindMicromapMemory(NriMicromap, NriMemory, ulong)"/>.</summary>
    public NriMicromap CreateMicromap(NriMicromapDesc desc)
    {
        var rayTracing = Device.RayTracing;
        fixed (MicromapUsageDesc* usages = desc.Usages.Span)
        {
            var native = NriRayTracingExtension.ToNative(desc, usages);
            Micromap* handle = null;
            NriException.Check(Table.CreateMicromap(Device.Raw, &native, &handle), "CreateMicromap");
            return new NriMicromap(rayTracing, handle);
        }
    }

    // ---------------------------------------------------------------- memory requirements

    /// <summary>Memory requirements for binding <paramref name="buffer"/> into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetBufferMemoryDesc(NriBuffer buffer, MemoryLocation location)
    {
        MemoryDesc desc;
        Table.GetBufferMemoryDesc(buffer.Live, location, &desc);
        return desc;
    }

    /// <summary>Memory requirements for binding <paramref name="texture"/> into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetTextureMemoryDesc(NriTexture texture, MemoryLocation location)
    {
        MemoryDesc desc;
        Table.GetTextureMemoryDesc(texture.Live, location, &desc);
        return desc;
    }

    /// <summary>Memory requirements for binding <paramref name="structure"/> into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetAccelerationStructureMemoryDesc(NriAccelerationStructure structure, MemoryLocation location)
    {
        MemoryDesc desc;
        Table.GetAccelerationStructureMemoryDesc(structure.Live, location, &desc);
        return desc;
    }

    /// <summary>Memory requirements for binding <paramref name="micromap"/> into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetMicromapMemoryDesc(NriMicromap micromap, MemoryLocation location)
    {
        MemoryDesc desc;
        Table.GetMicromapMemoryDesc(micromap.Live, location, &desc);
        return desc;
    }

    // ---------------------------------------------------------------- binding

    /// <summary>Binds each buffer into its memory; each memory refuses disposal until its buffers are disposed.</summary>
    public void BindBufferMemory(ReadOnlySpan<NriBufferMemoryBinding> bindings)
    {
        var native = stackalloc BindBufferMemoryDesc[bindings.Length];
        for (var i = 0; i < bindings.Length; i++) native[i] = bindings[i].ToNative();
        NriException.Check(Table.BindBufferMemory(native, (uint)bindings.Length), "BindBufferMemory");
        foreach (ref readonly var binding in bindings) binding.Buffer.BoundTo(binding.Memory);
    }

    /// <summary>Binds <paramref name="buffer"/> into <paramref name="memory"/>, which refuses disposal until the buffer is disposed.</summary>
    public void BindBufferMemory(NriBuffer buffer, NriMemory memory, ulong memoryOffset = 0) =>
        BindBufferMemory([new NriBufferMemoryBinding(buffer, memory, memoryOffset)]);

    /// <summary>Binds each texture into its memory; each memory refuses disposal until its textures are disposed.</summary>
    public void BindTextureMemory(ReadOnlySpan<NriTextureMemoryBinding> bindings)
    {
        var native = stackalloc BindTextureMemoryDesc[bindings.Length];
        for (var i = 0; i < bindings.Length; i++) native[i] = bindings[i].ToNative();
        NriException.Check(Table.BindTextureMemory(native, (uint)bindings.Length), "BindTextureMemory");
        foreach (ref readonly var binding in bindings) binding.Texture.BoundTo(binding.Memory);
    }

    /// <summary>Binds <paramref name="texture"/> into <paramref name="memory"/>, which refuses disposal until the texture is disposed.</summary>
    public void BindTextureMemory(NriTexture texture, NriMemory memory, ulong memoryOffset = 0) =>
        BindTextureMemory([new NriTextureMemoryBinding(texture, memory, memoryOffset)]);

    /// <summary>Binds each structure into its memory; each memory refuses disposal until its structures are disposed.</summary>
    public void BindAccelerationStructureMemory(ReadOnlySpan<(NriAccelerationStructure Structure, NriMemory Memory, ulong MemoryOffset)> bindings)
    {
        var native = stackalloc BindAccelerationStructureMemoryDesc[bindings.Length];
        for (var i = 0; i < bindings.Length; i++)
            native[i] = new BindAccelerationStructureMemoryDesc { accelerationStructure = bindings[i].Structure.Live, memory = bindings[i].Memory.Live, memoryOffset = bindings[i].MemoryOffset };
        NriException.Check(Table.BindAccelerationStructureMemory(native, (uint)bindings.Length), "BindAccelerationStructureMemory");
        foreach (var (structure, memory, _) in bindings) structure.BoundTo(memory);
    }

    /// <summary>Binds <paramref name="structure"/> into <paramref name="memory"/>, which refuses disposal until the structure is disposed.</summary>
    public void BindAccelerationStructureMemory(NriAccelerationStructure structure, NriMemory memory, ulong memoryOffset = 0) =>
        BindAccelerationStructureMemory([(structure, memory, memoryOffset)]);

    /// <summary>Binds each micromap into its memory; each memory refuses disposal until its micromaps are disposed.</summary>
    public void BindMicromapMemory(ReadOnlySpan<(NriMicromap Micromap, NriMemory Memory, ulong MemoryOffset)> bindings)
    {
        var native = stackalloc BindMicromapMemoryDesc[bindings.Length];
        for (var i = 0; i < bindings.Length; i++)
            native[i] = new BindMicromapMemoryDesc { micromap = bindings[i].Micromap.Live, memory = bindings[i].Memory.Live, memoryOffset = bindings[i].MemoryOffset };
        NriException.Check(Table.BindMicromapMemory(native, (uint)bindings.Length), "BindMicromapMemory");
        foreach (var (micromap, memory, _) in bindings) micromap.BoundTo(memory);
    }

    /// <summary>Binds <paramref name="micromap"/> into <paramref name="memory"/>, which refuses disposal until the micromap is disposed.</summary>
    public void BindMicromapMemory(NriMicromap micromap, NriMemory memory, ulong memoryOffset = 0) =>
        BindMicromapMemory([(micromap, memory, memoryOffset)]);

    // ---------------------------------------------------------------- grouped allocation

    /// <summary>
    /// <c>CalculateAllocationNumber</c> and <c>AllocateAndBindMemory</c>: allocates and binds memory
    /// for a group of unbound resources in as few allocations as NRI can manage. Returns the
    /// allocations; dispose them after the resources. NRI does not say which resource went into which
    /// allocation, so each allocation refuses disposal, throwing <see cref="InvalidOperationException"/>,
    /// while any resource of this call is alive (see <see cref="NriMemory"/>).
    /// </summary>
    public NriMemory[] AllocateAndBindMemory(MemoryLocation location, ReadOnlySpan<NriTexture> textures, ReadOnlySpan<NriBuffer> buffers,
        ReadOnlySpan<NriAccelerationStructure> accelerationStructures = default, ReadOnlySpan<NriMicromap> micromaps = default,
        ulong preferredMemorySize = 0, float residencyPriority = 0, bool vma = false)
    {
        var rawTextures = stackalloc Texture*[textures.Length];
        for (var i = 0; i < textures.Length; i++) rawTextures[i] = textures[i].Live;
        var rawBuffers = stackalloc Native.Buffer*[buffers.Length];
        for (var i = 0; i < buffers.Length; i++) rawBuffers[i] = buffers[i].Live;
        var rawStructures = stackalloc AccelerationStructure*[accelerationStructures.Length];
        for (var i = 0; i < accelerationStructures.Length; i++) rawStructures[i] = accelerationStructures[i].Live;
        var rawMicromaps = stackalloc Micromap*[micromaps.Length];
        for (var i = 0; i < micromaps.Length; i++) rawMicromaps[i] = micromaps[i].Live;

        var desc = new ResourceGroupDesc
        {
            memoryLocation = location,
            textures = rawTextures,
            textureNum = (uint)textures.Length,
            buffers = rawBuffers,
            bufferNum = (uint)buffers.Length,
            accelerationStructures = rawStructures,
            accelerationStructureNum = (uint)accelerationStructures.Length,
            micromaps = rawMicromaps,
            micromapNum = (uint)micromaps.Length,
            preferredMemorySize = preferredMemorySize,
            residencyPriority = residencyPriority,
            vma = vma ? (byte)1 : (byte)0,
        };

        var count = Table.CalculateAllocationNumber(Device.Raw, &desc);
        var handles = stackalloc Memory*[checked((int)count)];
        NriException.Check(Table.AllocateAndBindMemory(Device.Raw, &desc, handles), "AllocateAndBindMemory");

        // The allocations share one count, so each resource of the call holds every one of them.
        var result = new NriMemory[count];
        if (count == 0) return result; // NONE allocates nothing
        var group = Device.Resources.NewGroup(shared: true);
        for (var i = 0; i < count; i++) result[i] = new NriMemory(Device, handles[i], group);
        foreach (var texture in textures) texture.BoundTo(result[0]);
        foreach (var buffer in buffers) buffer.BoundTo(result[0]);
        foreach (var structure in accelerationStructures) structure.BoundTo(result[0]);
        foreach (var micromap in micromaps) micromap.BoundTo(result[0]);
        return result;
    }
}

public sealed unsafe partial class NriDevice
{
    private NriLegacyExtension? _legacy;
    private bool _legacyProbed;

    /// <summary>The Legacy extension (Vulkan-style create, bind and grouped allocation), or null when NRI does not offer it.</summary>
    public NriLegacyExtension? TryLegacy
    {
        get
        {
            if (!_legacyProbed)
            {
                NriLegacyExtension.TryAcquire(this, out var e);
                _legacy = e;
                _legacyProbed = true;
            }
            return _legacy;
        }
    }

    /// <summary>The Legacy extension. Throws <see cref="NriUnsupportedException"/> when absent.</summary>
    public NriLegacyExtension Legacy =>
        TryLegacy ?? throw new NriUnsupportedException("nriGetInterface(LegacyInterface)");
}
