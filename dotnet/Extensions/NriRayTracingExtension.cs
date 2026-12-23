// L3 — the RayTracing extension.
//
// Acceleration structures and micromaps are NRI objects destroyed through this table, so their
// handles hold the extension. Creating one allocates nothing managed: a streaming renderer rebuilds
// bottom levels and micromaps as pages arrive, so the descs are reusable (settable, slices of the
// caller's arrays) and the native desc is built in one native block. The descs that name buffers (geometries,
// builds, dispatch) have managed forms with the same field names; everything leaf-level
// (TopLevelInstance, TransformMatrix, BottomLevelAabb, ShaderGroupDesc, MicromapUsageDesc,
// MicromapTriangle) is the generated struct, used as is: those are the data layouts the GPU reads.

using System.Runtime.InteropServices;
using SharpNRI.Interop;
using SharpNRI.Native;
using Buffer = SharpNRI.Native.Buffer;

namespace SharpNRI;

/// <summary><c>BottomLevelTrianglesDesc</c> naming the wrappers.</summary>
/// <remarks>
/// For an <see cref="NriAccelerationStructureDesc"/>, NRI needs only to know whether a buffer is
/// present; pass <see cref="NriBuffer.HasBuffer"/> there and the real buffers at build time.
/// </remarks>
public readonly record struct NriBottomLevelTriangles(
    NriBuffer VertexBuffer,
    ulong VertexOffset,
    uint VertexNum,
    ushort VertexStride,
    Format VertexFormat,
    NriBuffer IndexBuffer = default,
    ulong IndexOffset = 0,
    uint IndexNum = 0,
    IndexType IndexType = IndexType.UINT32,
    NriBuffer TransformBuffer = default,
    ulong TransformOffset = 0,
    NriBottomLevelTrianglesMicromap? Micromap = null);

/// <summary><c>BottomLevelTrianglesMicromapDesc</c> naming the wrappers.</summary>
public readonly record struct NriBottomLevelTrianglesMicromap(
    NriMicromap Micromap,
    NriBuffer IndexBuffer = default,
    ulong IndexOffset = 0,
    uint BaseTriangle = 0,
    IndexType IndexType = IndexType.UINT32);

/// <summary><c>BottomLevelAabbsDesc</c> naming the wrapper. The buffer holds <c>BottomLevelAabb</c> entries.</summary>
public readonly record struct NriBottomLevelAabbs(NriBuffer Buffer, ulong Offset, uint Num, uint Stride);

/// <summary><c>BottomLevelGeometryDesc</c>: triangles or AABBs, with flags.</summary>
public readonly struct NriBottomLevelGeometry
{
    public BottomLevelGeometryBits Flags { get; init; }
    public BottomLevelGeometryType Type { get; private init; }
    public NriBottomLevelTriangles Triangles { get; private init; }
    public NriBottomLevelAabbs Aabbs { get; private init; }

    public static NriBottomLevelGeometry FromTriangles(in NriBottomLevelTriangles triangles, BottomLevelGeometryBits flags = BottomLevelGeometryBits.NONE) =>
        new() { Type = BottomLevelGeometryType.TRIANGLES, Triangles = triangles, Flags = flags };

    public static NriBottomLevelGeometry FromAabbs(in NriBottomLevelAabbs aabbs, BottomLevelGeometryBits flags = BottomLevelGeometryBits.NONE) =>
        new() { Type = BottomLevelGeometryType.AABBS, Aabbs = aabbs, Flags = flags };
}

/// <summary><c>AccelerationStructureDesc</c> in managed form. Settable, so one desc can be reused for every creation.</summary>
public sealed class NriAccelerationStructureDesc
{
    public required AccelerationStructureType Type { get; set; }

    /// <summary>Bottom level: the geometries (buffers may be <see cref="NriBuffer.HasBuffer"/>), a slice of the caller's array. Top level: unused.</summary>
    public ReadOnlyMemory<NriBottomLevelGeometry> Geometries { get; set; }

    /// <summary>Top level: the instance count. Bottom level: ignored, the geometry count is used.</summary>
    public uint InstanceNum { get; set; }

    public AccelerationStructureBits Flags { get; set; }

    /// <summary>From <c>CmdWriteAccelerationStructureSizes</c>, for a compacted copy.</summary>
    public ulong OptimizedSize { get; set; }
}

/// <summary><c>MicromapDesc</c> in managed form. Settable, so one desc can be reused for every creation.</summary>
public sealed class NriMicromapDesc
{
    /// <summary>The usage histogram, a slice of the caller's array.</summary>
    public required ReadOnlyMemory<MicromapUsageDesc> Usages { get; set; }

    public MicromapBits Flags { get; set; }
    public ulong OptimizedSize { get; set; }
}

/// <summary><c>RayTracingPipelineDesc</c> in managed form.</summary>
public sealed class NriRayTracingPipelineDesc
{
    public required NriPipelineLayout PipelineLayout { get; init; }

    /// <summary>The shader library; <see cref="ShaderGroups"/> index into it starting from 1.</summary>
    public required NriShaderDesc[] Shaders { get; init; }

    public required ShaderGroupDesc[] ShaderGroups { get; init; }
    public uint RecursionMaxDepth { get; init; } = 1;
    public uint RayPayloadMaxSize { get; init; }
    public uint RayHitAttributeMaxSize { get; init; }
    /// <summary>
    /// Constants every shader group reads from its own shader binding table record, after the identifier
    /// (<c>NRI_SHADER_RECORD</c> in HLSL). <c>size</c> 0 (the default): records hold identifiers only.
    /// Otherwise a multiple of 4, at most <c>shaderStage.rayTracing.shaderRecordMaxSize</c>.
    /// </summary>
    public ShaderRecordDesc ShaderRecord { get; init; }

    public RayTracingPipelineBits Flags { get; init; }
    public Robustness Robustness { get; init; }
    public NriPipelineCache? Cache { get; init; }
}

/// <summary>
/// <c>ShaderTableDesc</c> as spans: one record per group index, with <c>recordDataSize</c> bytes of data
/// each, one after the other in <paramref name="data"/>.
/// </summary>
public readonly ref struct NriShaderTable(ReadOnlySpan<uint> shaderGroups, ReadOnlySpan<byte> data = default)
{
    /// <summary>0-based indices of the pipeline's shader groups, one per record; the same group may repeat.</summary>
    public ReadOnlySpan<uint> ShaderGroups { get; } = shaderGroups;

    /// <summary>The records' constants, packed; empty leaves those bytes of the table as they are.</summary>
    public ReadOnlySpan<byte> Data { get; } = data;
}

/// <summary><c>ShaderBindingTableDesc</c> as spans. Only the counts and <see cref="RecordDataSize"/> decide the layout.</summary>
public readonly ref struct NriShaderBindingTable
{
    /// <summary>The pipeline's <see cref="NriRayTracingPipelineDesc.ShaderRecord"/> size.</summary>
    public uint RecordDataSize { get; init; }

    /// <summary>Exactly one record.</summary>
    public NriShaderTable Raygen { get; init; }

    public NriShaderTable Miss { get; init; }
    public NriShaderTable Hit { get; init; }
    public NriShaderTable Callable { get; init; }
}

/// <summary><c>BuildTopLevelAccelerationStructureDesc</c> naming the wrappers.</summary>
public readonly record struct NriBuildTopLevelAccelerationStructure(
    NriAccelerationStructure Dst,
    uint InstanceNum,
    NriBuffer InstanceBuffer,
    ulong InstanceOffset,
    NriBuffer ScratchBuffer,
    ulong ScratchOffset = 0,
    NriAccelerationStructure Src = default);

/// <summary><c>BuildBottomLevelAccelerationStructureDesc</c> naming the wrappers.</summary>
public readonly record struct NriBuildBottomLevelAccelerationStructure(
    NriAccelerationStructure Dst,
    NriBottomLevelGeometry[] Geometries,
    NriBuffer ScratchBuffer,
    ulong ScratchOffset = 0,
    NriAccelerationStructure Src = default);

/// <summary><c>BuildMicromapDesc</c> naming the wrappers.</summary>
public readonly record struct NriBuildMicromap(
    NriMicromap Dst,
    NriBuffer DataBuffer,
    ulong DataOffset,
    NriBuffer TriangleBuffer,
    ulong TriangleOffset,
    NriBuffer ScratchBuffer,
    ulong ScratchOffset = 0);

/// <summary><c>StridedBufferRegion</c> naming the wrapper. A <c>default</c> buffer is an absent table.</summary>
public readonly record struct NriStridedBufferRegion(NriBuffer Buffer, ulong Offset = 0, ulong Size = 0, ulong Stride = 0)
{
    internal unsafe StridedBufferRegion ToNative() => new() { buffer = Buffer.RawOrNull, offset = Offset, size = Size, stride = Stride };
}

/// <summary><c>DispatchRaysDesc</c> naming the wrappers.</summary>
public readonly record struct NriDispatchRays(
    NriStridedBufferRegion RaygenShaderRecord,
    NriStridedBufferRegion MissShaderBindingTable,
    NriStridedBufferRegion HitShaderBindingTable,
    NriStridedBufferRegion CallableShaderBindingTable,
    uint Width,
    uint Height = 1,
    uint Depth = 1);

/// <summary>A bottom- or top-level acceleration structure.</summary>
/// <remarks>
/// A handle (readonly struct), as NRI's own AccelerationStructure* is: copies refer to the same
/// structure, <see cref="Dispose"/> destroys it once (later copies do nothing), and <c>default</c> is
/// no structure. See NriBuffer.cs for what the device's registry keeps in a class's place.
/// </remarks>
public readonly unsafe struct NriAccelerationStructure : IDisposable, IEquatable<NriAccelerationStructure>
{
    private readonly NriRayTracingExtension? _extension;
    private readonly AccelerationStructure* _handle;
    private readonly ulong _generation;

    internal NriAccelerationStructure(NriRayTracingExtension extension, AccelerationStructure* handle, AccelerationStructureType type)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _extension = extension;
        _handle = handle;
        Type = type;
        _generation = extension.Device.Resources.Register(handle);
    }

    /// <exception cref="InvalidOperationException">On <c>default</c>.</exception>
    public NriRayTracingExtension Extension => _extension ?? throw new InvalidOperationException("default(NriAccelerationStructure) is no acceleration structure.");

    public NriDevice Device => Extension.Device;
    public AccelerationStructureType Type { get; }

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>True once this structure was destroyed through any copy of the handle.</summary>
    public bool IsDisposed => _handle is not null && !Device.Resources.IsLive(_handle, _generation);

    internal AccelerationStructure* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriAccelerationStructure) is no acceleration structure.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal AccelerationStructure* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal AccelerationStructure* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriAccelerationStructure));

    /// <summary>NRI's own <c>nri::AccelerationStructure*</c>. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    /// <summary>For <c>TopLevelInstance.accelerationStructureHandle</c>.</summary>
    public ulong GpuHandle => Extension.Table.GetAccelerationStructureHandle(Live);

    public ulong BuildScratchBufferSize => Extension.Table.GetAccelerationStructureBuildScratchBufferSize(Live);
    public ulong UpdateScratchBufferSize => Extension.Table.GetAccelerationStructureUpdateScratchBufferSize(Live);

    /// <summary>The buffer backing the structure, for barriers. Owned by the structure: disposing it is a no-op.</summary>
    public NriBuffer Buffer => new(Device, Extension.Table.GetAccelerationStructureBuffer(Live), owned: false);

    /// <summary>A descriptor for binding as <c>ACCELERATION_STRUCTURE</c>.</summary>
    public NriDescriptor CreateDescriptor()
    {
        Descriptor* descriptor = null;
        NriException.Check(Extension.Table.CreateAccelerationStructureDescriptor(Live, &descriptor), "CreateAccelerationStructureDescriptor");
        return new NriDescriptor(Device, descriptor, NriDescriptorKind.TextureView);
    }

    /// <summary><c>ID3D12Resource*</c> or <c>VkAccelerationStructureKHR</c>. Last resort.</summary>
    public ulong GetNativeObject() => Extension.Table.GetAccelerationStructureNativeObject(Live);

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>Bound into or placed in <paramref name="memory"/>, which then refuses disposal while this structure lives.</summary>
    internal void BoundTo(NriMemory memory) => Device.Resources.Bind(_handle, _generation, memory.Raw, memory.Generation);

    /// <summary>Destroys the structure and its backing buffer. A no-op for a second call or a copy of a handle already disposed.</summary>
    public void Dispose()
    {
        if (_handle is null || NriObject.ProcessExiting) return;
        if (Device.Resources.Release(_handle, _generation))
        {
            Extension.Table.DestroyAccelerationStructure(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriAccelerationStructure other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_extension, other._extension);
    public override bool Equals(object? obj) => obj is NriAccelerationStructure other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriAccelerationStructure left, NriAccelerationStructure right) => left.Equals(right);
    public static bool operator !=(NriAccelerationStructure left, NriAccelerationStructure right) => !left.Equals(right);
}

/// <summary>An opacity micromap.</summary>
/// <remarks>A handle (readonly struct); see <see cref="NriAccelerationStructure"/>.</remarks>
public readonly unsafe struct NriMicromap : IDisposable, IEquatable<NriMicromap>
{
    private readonly NriRayTracingExtension? _extension;
    private readonly Micromap* _handle;
    private readonly ulong _generation;

    internal NriMicromap(NriRayTracingExtension extension, Micromap* handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _extension = extension;
        _handle = handle;
        _generation = extension.Device.Resources.Register(handle);
    }

    /// <exception cref="InvalidOperationException">On <c>default</c>.</exception>
    public NriRayTracingExtension Extension => _extension ?? throw new InvalidOperationException("default(NriMicromap) is no micromap.");

    public NriDevice Device => Extension.Device;

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>True once this micromap was destroyed through any copy of the handle.</summary>
    public bool IsDisposed => _handle is not null && !Device.Resources.IsLive(_handle, _generation);

    internal Micromap* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriMicromap) is no micromap.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal Micromap* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal Micromap* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriMicromap));

    /// <summary>NRI's own <c>nri::Micromap*</c>. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    public ulong BuildScratchBufferSize => Extension.Table.GetMicromapBuildScratchBufferSize(Live);

    /// <summary>The buffer backing the micromap, for barriers. Owned by the micromap: disposing it is a no-op.</summary>
    public NriBuffer Buffer => new(Device, Extension.Table.GetMicromapBuffer(Live), owned: false);

    public ulong GetNativeObject() => Extension.Table.GetMicromapNativeObject(Live);

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>Bound into or placed in <paramref name="memory"/>, which then refuses disposal while this micromap lives.</summary>
    internal void BoundTo(NriMemory memory) => Device.Resources.Bind(_handle, _generation, memory.Raw, memory.Generation);

    /// <summary>Destroys the micromap and its backing buffer. A no-op for a second call or a copy of a handle already disposed.</summary>
    public void Dispose()
    {
        if (_handle is null || NriObject.ProcessExiting) return;
        if (Device.Resources.Release(_handle, _generation))
        {
            Extension.Table.DestroyMicromap(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriMicromap other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_extension, other._extension);
    public override bool Equals(object? obj) => obj is NriMicromap other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriMicromap left, NriMicromap right) => left.Equals(right);
    public static bool operator !=(NriMicromap left, NriMicromap right) => !left.Equals(right);
}

/// <summary>NRI's <c>RayTracingInterface</c>. Acquire through <see cref="NriDevice.RayTracing"/>; requires <c>features.rayTracing</c>.</summary>
public sealed unsafe class NriRayTracingExtension
{
    internal readonly RayTracingInterface Table;

    internal NriRayTracingExtension(NriDevice device, in RayTracingInterface table)
    {
        Device = device;
        Table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriRayTracingExtension? extension)
    {
        if (InterfaceTable.TryAcquire<RayTracingInterface>(device.Raw, "RayTracingInterface", out var table))
        {
            extension = new NriRayTracingExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    // ---------------------------------------------------------------- pipeline

    public NriPipeline CreateRayTracingPipeline(NriRayTracingPipelineDesc desc)
    {
        ArgumentNullException.ThrowIfNull(desc);
        using var shaders = new NriPipeline.ShaderArray(desc.Shaders);

        var library = new ShaderLibraryDesc { shaders = shaders.Pointer, shaderNum = shaders.Count };
        fixed (ShaderGroupDesc* groups = desc.ShaderGroups)
        {
            var native = new RayTracingPipelineDesc
            {
                pipelineLayout = desc.PipelineLayout.Raw,
                shaderLibrary = &library,
                shaderGroups = groups,
                shaderGroupNum = (uint)desc.ShaderGroups.Length,
                recursionMaxDepth = desc.RecursionMaxDepth,
                rayPayloadMaxSize = desc.RayPayloadMaxSize,
                rayHitAttributeMaxSize = desc.RayHitAttributeMaxSize,
                shaderRecord = desc.ShaderRecord,
                flags = desc.Flags,
                robustness = desc.Robustness,
                cache = desc.Cache is null ? null : desc.Cache.Raw,
            };

            Pipeline* handle = null;
            NriException.Check(Table.CreateRayTracingPipeline(Device.Raw, &native, &handle), "CreateRayTracingPipeline");
            return new NriPipeline(Device, handle, BindPoint.RAY_TRACING);
        }
    }

    /// <summary>
    /// Writes shader group identifiers for the shader binding table. <paramref name="dstStride"/>
    /// must be at least <c>shaderStage.rayTracing.shaderGroupIdentifierSize</c>; bytes between
    /// identifiers are preserved.
    /// </summary>
    public void WriteShaderGroupIdentifiers(NriPipeline pipeline, uint baseShaderGroupIndex, uint shaderGroupNum, uint dstStride, Span<byte> dst)
    {
        var needed = (ulong)shaderGroupNum * dstStride; // 64-bit: a 32-bit product wraps and lets a short span through
        if ((ulong)dst.Length < needed)
            throw new ArgumentException($"dst holds {dst.Length} bytes; {shaderGroupNum} groups at stride {dstStride} need {needed}", nameof(dst));
        fixed (byte* p = dst)
        {
            NriException.Check(Table.WriteShaderGroupIdentifiers(pipeline.Raw, baseShaderGroupIndex, shaderGroupNum, dstStride, p), "WriteShaderGroupIdentifiers");
        }
    }

    /// <summary>
    /// Where each table goes in a buffer, and its size, relative to an offset aligned to
    /// <c>memoryAlignment.shaderBindingTableOffset</c>: what <see cref="WriteShaderBindingTable"/> writes and
    /// <see cref="DispatchRays"/> takes.
    /// </summary>
    public ShaderBindingTableLayout GetShaderBindingTableLayout(in NriShaderBindingTable table)
    {
        RequireOneRaygen(table);
        // Only the counts are read
        var native = new ShaderBindingTableDesc
        {
            recordDataSize = table.RecordDataSize,
            miss = { recordNum = (uint)table.Miss.ShaderGroups.Length },
            hit = { recordNum = (uint)table.Hit.ShaderGroups.Length },
            callable = { recordNum = (uint)table.Callable.ShaderGroups.Length },
        };
        ShaderBindingTableLayout layout;
        NriException.Check(Table.GetShaderBindingTableLayout(Device.Raw, &native, &layout), "GetShaderBindingTableLayout");
        return layout;
    }

    /// <summary>
    /// Writes a whole shader binding table, identifiers and record data, into <paramref name="dst"/>
    /// (mapped memory of at least <see cref="GetShaderBindingTableLayout"/>'s <c>size</c>). Bytes in between
    /// are preserved. No managed allocation.
    /// </summary>
    public void WriteShaderBindingTable(NriPipeline pipeline, in NriShaderBindingTable table, Span<byte> dst)
    {
        RequireOneRaygen(table);
        var recordNum = checked(1 + table.Miss.ShaderGroups.Length + table.Hit.ShaderGroups.Length + table.Callable.ShaderGroups.Length);
        ShaderRecord* heap = null;
        var records = recordNum <= 64 ? stackalloc ShaderRecord[recordNum] : new Span<ShaderRecord>(heap = (ShaderRecord*)NativeMemory.Alloc((nuint)recordNum, (nuint)sizeof(ShaderRecord)), recordNum);
        try
        {
            fixed (ShaderRecord* p = records)
            fixed (byte* raygenData = table.Raygen.Data)
            fixed (byte* missData = table.Miss.Data)
            fixed (byte* hitData = table.Hit.Data)
            fixed (byte* callableData = table.Callable.Data)
            fixed (byte* dstPtr = dst)
            {
                var next = p;
                var raygen = Records(table.Raygen, raygenData, table.RecordDataSize, ref next, nameof(table.Raygen));
                var native = new ShaderBindingTableDesc
                {
                    recordDataSize = table.RecordDataSize,
                    raygen = *raygen.records,
                    miss = Records(table.Miss, missData, table.RecordDataSize, ref next, nameof(table.Miss)),
                    hit = Records(table.Hit, hitData, table.RecordDataSize, ref next, nameof(table.Hit)),
                    callable = Records(table.Callable, callableData, table.RecordDataSize, ref next, nameof(table.Callable)),
                };
                NriException.Check(Table.WriteShaderBindingTable(pipeline.Raw, &native, (ulong)dst.Length, dstPtr), "WriteShaderBindingTable");
            }
        }
        finally
        {
            NativeMemory.Free(heap);
        }
    }

    private static void RequireOneRaygen(in NriShaderBindingTable table)
    {
        if (table.Raygen.ShaderGroups.Length != 1)
            throw new ArgumentException($"Raygen has {table.Raygen.ShaderGroups.Length} records; a dispatch uses exactly one", nameof(table));
    }

    private static ShaderTableDesc Records(in NriShaderTable table, byte* data, uint recordDataSize, ref ShaderRecord* next, string name)
    {
        var groups = table.ShaderGroups;
        if (data is not null && (ulong)table.Data.Length != (ulong)groups.Length * recordDataSize)
            throw new ArgumentException($"{name}.Data has {table.Data.Length} bytes; {groups.Length} records of {recordDataSize} bytes need {(ulong)groups.Length * recordDataSize}", nameof(table));
        var first = next;
        for (var i = 0; i < groups.Length; i++)
            *next++ = new ShaderRecord { shaderGroupIndex = groups[i], data = data is null ? null : data + (nuint)i * recordDataSize };
        return new ShaderTableDesc { records = groups.Length == 0 ? null : first, recordNum = (uint)groups.Length };
    }

    // ---------------------------------------------------------------- acceleration structures

    public NriAccelerationStructure CreateCommittedAccelerationStructure(MemoryLocation location, NriAccelerationStructureDesc desc, float priority = 0)
    {
        using var native = new AccelerationStructureDescNative(desc);
        AccelerationStructure* handle = null;
        NriException.Check(Table.CreateCommittedAccelerationStructure(Device.Raw, location, priority, native.Pointer, &handle), "CreateCommittedAccelerationStructure");
        return new NriAccelerationStructure(this, handle, desc.Type);
    }

    /// <summary>A structure placed into <paramref name="memory"/> at an offset; the memory refuses disposal until the structure is disposed.</summary>
    public NriAccelerationStructure CreatePlacedAccelerationStructure(NriMemory memory, ulong offset, NriAccelerationStructureDesc desc)
    {
        using var native = new AccelerationStructureDescNative(desc);
        AccelerationStructure* handle = null;
        NriException.Check(Table.CreatePlacedAccelerationStructure(Device.Raw, memory.Live, offset, native.Pointer, &handle), "CreatePlacedAccelerationStructure");
        var structure = new NriAccelerationStructure(this, handle, desc.Type);
        structure.BoundTo(memory);
        return structure;
    }

    /// <summary>Requirements for a structure that does not exist yet. Requires <c>features.getMemoryDesc2</c>.</summary>
    public MemoryDesc GetAccelerationStructureMemoryDesc(NriAccelerationStructureDesc desc, MemoryLocation location)
    {
        using var native = new AccelerationStructureDescNative(desc);
        MemoryDesc memory;
        Table.GetAccelerationStructureMemoryDesc2(Device.Raw, native.Pointer, location, &memory);
        return memory;
    }

    // ---------------------------------------------------------------- micromaps

    public NriMicromap CreateCommittedMicromap(MemoryLocation location, NriMicromapDesc desc, float priority = 0)
    {
        fixed (MicromapUsageDesc* usages = desc.Usages.Span)
        {
            var native = ToNative(desc, usages);
            Micromap* handle = null;
            NriException.Check(Table.CreateCommittedMicromap(Device.Raw, location, priority, &native, &handle), "CreateCommittedMicromap");
            return new NriMicromap(this, handle);
        }
    }

    /// <summary>A micromap placed into <paramref name="memory"/> at an offset; the memory refuses disposal until the micromap is disposed.</summary>
    public NriMicromap CreatePlacedMicromap(NriMemory memory, ulong offset, NriMicromapDesc desc)
    {
        fixed (MicromapUsageDesc* usages = desc.Usages.Span)
        {
            var native = ToNative(desc, usages);
            Micromap* handle = null;
            NriException.Check(Table.CreatePlacedMicromap(Device.Raw, memory.Live, offset, &native, &handle), "CreatePlacedMicromap");
            var micromap = new NriMicromap(this, handle);
            micromap.BoundTo(memory);
            return micromap;
        }
    }

    public MemoryDesc GetMicromapMemoryDesc(NriMicromapDesc desc, MemoryLocation location)
    {
        fixed (MicromapUsageDesc* usages = desc.Usages.Span)
        {
            var native = ToNative(desc, usages);
            MemoryDesc memory;
            Table.GetMicromapMemoryDesc2(Device.Raw, &native, location, &memory);
            return memory;
        }
    }

    internal static MicromapDesc ToNative(NriMicromapDesc desc, MicromapUsageDesc* usages) => new()
    {
        optimizedSize = desc.OptimizedSize,
        usages = usages,
        usageNum = (uint)desc.Usages.Length,
        flags = desc.Flags,
    };

    // ---------------------------------------------------------------- commands

    public void BuildMicromaps(NriCommandBuffer commandBuffer, ReadOnlySpan<NriBuildMicromap> builds)
    {
        var native = stackalloc BuildMicromapDesc[builds.Length];
        for (var i = 0; i < builds.Length; i++)
        {
            ref readonly var b = ref builds[i];
            native[i] = new BuildMicromapDesc
            {
                dst = b.Dst.Raw,
                dataBuffer = b.DataBuffer.Raw, dataOffset = b.DataOffset,
                triangleBuffer = b.TriangleBuffer.Raw, triangleOffset = b.TriangleOffset,
                scratchBuffer = b.ScratchBuffer.Raw, scratchOffset = b.ScratchOffset,
            };
        }
        Table.CmdBuildMicromaps(commandBuffer.Raw, native, (uint)builds.Length);
    }

    public void WriteMicromapSizes(NriCommandBuffer commandBuffer, ReadOnlySpan<NriMicromap> micromaps, NriQueryPool queryPool, uint queryPoolOffset)
    {
        var raw = stackalloc Micromap*[micromaps.Length];
        for (var i = 0; i < micromaps.Length; i++) raw[i] = micromaps[i].Raw;
        Table.CmdWriteMicromapSizes(commandBuffer.Raw, raw, (uint)micromaps.Length, queryPool.Raw, queryPoolOffset);
    }

    public void CopyMicromap(NriCommandBuffer commandBuffer, NriMicromap dst, NriMicromap src, CopyMode mode) =>
        Table.CmdCopyMicromap(commandBuffer.Raw, dst.Raw, src.Raw, mode);

    public void BuildTopLevelAccelerationStructures(NriCommandBuffer commandBuffer, ReadOnlySpan<NriBuildTopLevelAccelerationStructure> builds)
    {
        var native = stackalloc BuildTopLevelAccelerationStructureDesc[builds.Length];
        for (var i = 0; i < builds.Length; i++)
        {
            ref readonly var b = ref builds[i];
            native[i] = new BuildTopLevelAccelerationStructureDesc
            {
                dst = b.Dst.Raw,
                src = b.Src.RawOrNull,
                instanceNum = b.InstanceNum,
                instanceBuffer = b.InstanceBuffer.Raw, instanceOffset = b.InstanceOffset,
                scratchBuffer = b.ScratchBuffer.Raw, scratchOffset = b.ScratchOffset,
            };
        }
        Table.CmdBuildTopLevelAccelerationStructures(commandBuffer.Raw, native, (uint)builds.Length);
    }

    public void BuildTopLevelAccelerationStructure(NriCommandBuffer commandBuffer, in NriBuildTopLevelAccelerationStructure build) =>
        BuildTopLevelAccelerationStructures(commandBuffer, new ReadOnlySpan<NriBuildTopLevelAccelerationStructure>(in build));

    /// <summary>
    /// Builds bottom-level structures. The geometry arrays are marshalled on the stack per call;
    /// keep the total geometry count per call modest (hundreds, not tens of thousands).
    /// </summary>
    public void BuildBottomLevelAccelerationStructures(NriCommandBuffer commandBuffer, ReadOnlySpan<NriBuildBottomLevelAccelerationStructure> builds)
    {
        var total = 0;
        foreach (ref readonly var b in builds) total += b.Geometries.Length;

        var geometries = stackalloc BottomLevelGeometryDesc[total];
        var micromaps = stackalloc BottomLevelTrianglesMicromapDesc[total];
        var native = stackalloc BuildBottomLevelAccelerationStructureDesc[builds.Length];

        var next = 0;
        for (var i = 0; i < builds.Length; i++)
        {
            ref readonly var b = ref builds[i];
            var first = next;
            foreach (ref readonly var g in b.Geometries.AsSpan())
            {
                geometries[next] = ToNative(in g, &micromaps[next], forCreation: false);
                next++;
            }
            native[i] = new BuildBottomLevelAccelerationStructureDesc
            {
                dst = b.Dst.Raw,
                src = b.Src.RawOrNull,
                geometries = geometries + first,
                geometryNum = (uint)b.Geometries.Length,
                scratchBuffer = b.ScratchBuffer.Raw, scratchOffset = b.ScratchOffset,
            };
        }
        Table.CmdBuildBottomLevelAccelerationStructures(commandBuffer.Raw, native, (uint)builds.Length);
    }

    public void BuildBottomLevelAccelerationStructure(NriCommandBuffer commandBuffer, in NriBuildBottomLevelAccelerationStructure build) =>
        BuildBottomLevelAccelerationStructures(commandBuffer, new ReadOnlySpan<NriBuildBottomLevelAccelerationStructure>(in build));

    public void WriteAccelerationStructureSizes(NriCommandBuffer commandBuffer, ReadOnlySpan<NriAccelerationStructure> structures, NriQueryPool queryPool, uint queryPoolOffset)
    {
        var raw = stackalloc AccelerationStructure*[structures.Length];
        for (var i = 0; i < structures.Length; i++) raw[i] = structures[i].Raw;
        Table.CmdWriteAccelerationStructureSizes(commandBuffer.Raw, raw, (uint)structures.Length, queryPool.Raw, queryPoolOffset);
    }

    public void CopyAccelerationStructure(NriCommandBuffer commandBuffer, NriAccelerationStructure dst, NriAccelerationStructure src, CopyMode mode) =>
        Table.CmdCopyAccelerationStructure(commandBuffer.Raw, dst.Raw, src.Raw, mode);

    public void DispatchRays(NriCommandBuffer commandBuffer, in NriDispatchRays desc)
    {
        var native = new DispatchRaysDesc
        {
            raygenShaderRecord = desc.RaygenShaderRecord.ToNative(),
            missShaderBindingTable = desc.MissShaderBindingTable.ToNative(),
            hitShaderBindingTable = desc.HitShaderBindingTable.ToNative(),
            callableShaderBindingTable = desc.CallableShaderBindingTable.ToNative(),
            width = desc.Width, height = desc.Height, depth = desc.Depth,
        };
        Table.CmdDispatchRays(commandBuffer.Raw, &native);
    }

    /// <summary>The buffer holds <c>DispatchRaysIndirectDesc</c> commands.</summary>
    public void DispatchRaysIndirect(NriCommandBuffer commandBuffer, NriBuffer buffer, ulong offset) =>
        Table.CmdDispatchRaysIndirect(commandBuffer.Raw, buffer.Raw, offset);

    // ---------------------------------------------------------------- marshalling

    private static Buffer* RawOrNull(NriBuffer buffer) => buffer.RawOrNull;

    internal static BottomLevelGeometryDesc ToNative(in NriBottomLevelGeometry g, BottomLevelTrianglesMicromapDesc* micromapSlot, bool forCreation)
    {
        var native = new BottomLevelGeometryDesc { flags = g.Flags, type = g.Type };
        if (g.Type == BottomLevelGeometryType.AABBS)
        {
            native.aabbs = new BottomLevelAabbsDesc { buffer = g.Aabbs.Buffer.Raw, offset = g.Aabbs.Offset, num = g.Aabbs.Num, stride = g.Aabbs.Stride };
            return native;
        }

        var t = g.Triangles;
        BottomLevelTrianglesMicromapDesc* micromap = null;
        if (t.Micromap is { } m)
        {
            *micromapSlot = new BottomLevelTrianglesMicromapDesc
            {
                micromap = m.Micromap.RawOrNull,
                indexBuffer = RawOrNull(m.IndexBuffer),
                indexOffset = m.IndexOffset,
                baseTriangle = m.BaseTriangle,
                indexType = m.IndexType,
            };
            micromap = micromapSlot;
        }

        native.triangles = new BottomLevelTrianglesDesc
        {
            vertexBuffer = t.VertexBuffer.Raw, vertexOffset = t.VertexOffset, vertexNum = t.VertexNum, vertexStride = t.VertexStride, vertexFormat = t.VertexFormat,
            indexBuffer = RawOrNull(t.IndexBuffer), indexOffset = t.IndexOffset, indexNum = t.IndexNum, indexType = t.IndexType,
            transformBuffer = RawOrNull(t.TransformBuffer), transformOffset = t.TransformOffset,
            micromap = micromap,
        };
        _ = forCreation;
        return native;
    }

    /// <summary>
    /// <c>AccelerationStructureDesc</c> with its geometries and their micromap descs in one native block:
    /// no managed allocation, so a bottom level rebuilt per frame costs nothing on the managed heap.
    /// </summary>
    internal readonly ref struct AccelerationStructureDescNative : IDisposable
    {
        private readonly AccelerationStructureDesc* _desc;

        public AccelerationStructureDescNative(NriAccelerationStructureDesc desc)
        {
            ArgumentNullException.ThrowIfNull(desc);
            var geometries = desc.Geometries.Span;
            var n = desc.Type == AccelerationStructureType.BOTTOM_LEVEL ? geometries.Length : 0;
            var bytes = (nuint)sizeof(AccelerationStructureDesc) + (nuint)n * (nuint)(sizeof(BottomLevelGeometryDesc) + sizeof(BottomLevelTrianglesMicromapDesc));
            var block = (byte*)NativeMemory.Alloc(bytes);
            _desc = (AccelerationStructureDesc*)block;
            var native = (BottomLevelGeometryDesc*)(block + sizeof(AccelerationStructureDesc));
            var micromaps = (BottomLevelTrianglesMicromapDesc*)(native + n);
            try
            {
                for (var i = 0; i < n; i++) native[i] = ToNative(in geometries[i], micromaps + i, forCreation: true);
            }
            catch
            {
                NativeMemory.Free(block); // a default buffer in a geometry: the caller's using never got the block
                throw;
            }
            *_desc = new AccelerationStructureDesc
            {
                optimizedSize = desc.OptimizedSize,
                geometries = n == 0 ? null : native,
                geometryOrInstanceNum = desc.Type == AccelerationStructureType.BOTTOM_LEVEL ? (uint)n : desc.InstanceNum,
                flags = desc.Flags,
                type = desc.Type,
            };
        }

        public AccelerationStructureDesc* Pointer => _desc;

        public void Dispose() => NativeMemory.Free(_desc);
    }
}
