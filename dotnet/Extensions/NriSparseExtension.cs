// L3 — the Sparse extension (NRISparse.h).
//
// Sparse resources (D3D12 reserved resources, Vulkan sparse residency, D3D11 tiled resources): buffers and
// textures created with CreateSparseBuffer / CreateSparseTexture have no memory behind them; tiles of
// NriApi.SPARSE_TILE_SIZE bytes are bound to and unbound from NriMemory on a queue, ordered only by
// the call's fences. Textures are TEXTURE_2D with FormatSupportBits.SPARSE (arrays with packed mips at
// tiers.sparseResources >= 4) or TEXTURE_3D with SPARSE_3D, one sample, a color format; mips below
// TextureSparseDesc.standardMipNum bind by tile-aligned regions of a layer, the rest (the packed mips)
// per layer as one unit. Memory for tiles is AllocateMemory with the type of GetSparseBufferMemoryDesc /
// GetSparseTextureMemoryDesc; one NriMemory holds tiles of many
// resources (tiers.memory 0: of one category only).
//
// The binding does not track which tiles live in which memory: freeing memory that tiles are still
// bound to is undefined, as in C++. Available when tiers.sparseResources != 0.

using SharpNRI.Interop;
using SharpNRI.Native;

namespace SharpNRI;

/// <summary>NRI's <c>SparseInterface</c>. Acquire through <see cref="NriDevice.Sparse"/>.</summary>
public sealed unsafe class NriSparseExtension
{
    internal readonly SparseInterface Table;

    internal NriSparseExtension(NriDevice device, in SparseInterface table)
    {
        Device = device;
        Table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriSparseExtension? extension)
    {
        if (InterfaceTable.TryAcquire<SparseInterface>(device.Raw, "SparseInterface", out var table))
        {
            extension = new NriSparseExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    /// <summary><c>CreateSparseBuffer</c>: a buffer without memory whose tiles are bound with <see cref="BindSparseMemory"/> (NRI adds <c>SPARSE</c> to its usage).</summary>
    public NriBuffer CreateSparseBuffer(in BufferDesc desc)
    {
        Native.Buffer* handle = null;
        fixed (BufferDesc* p = &desc) NriException.Check(Table.CreateSparseBuffer(Device.Raw, p, &handle), "CreateSparseBuffer");
        return new NriBuffer(Device, handle);
    }

    /// <summary><c>CreateSparseTexture</c>: a texture without memory whose tiles are bound with <see cref="BindSparseMemory"/> (NRI adds <c>SPARSE</c> to its usage).</summary>
    public NriTexture CreateSparseTexture(in TextureDesc desc)
    {
        Texture* handle = null;
        fixed (TextureDesc* p = &desc) NriException.Check(Table.CreateSparseTexture(Device.Raw, p, &handle), "CreateSparseTexture");
        return new NriTexture(Device, handle);
    }

    /// <summary><c>GetSparseBufferMemoryDesc</c>: the memory type and alignment for the buffer's tiles, in <c>DEVICE</c> memory; the size is the whole buffer's.</summary>
    public MemoryDesc GetSparseBufferMemoryDesc(NriBuffer buffer)
    {
        MemoryDesc desc;
        Table.GetSparseBufferMemoryDesc(buffer.Live, &desc);
        return desc;
    }

    /// <summary><c>GetSparseTextureMemoryDesc</c>: the memory type and alignment for the texture's tiles, in <c>DEVICE</c> memory; the size is the whole texture's.</summary>
    public MemoryDesc GetSparseTextureMemoryDesc(NriTexture texture)
    {
        MemoryDesc desc;
        Table.GetSparseTextureMemoryDesc(texture.Live, &desc);
        return desc;
    }

    /// <summary><c>GetTextureSparseDesc</c>: the tile shape in texels, the standard and packed mips, and the packed mips' tile count per layer.</summary>
    public TextureSparseDesc GetTextureSparseDesc(NriTexture texture)
    {
        TextureSparseDesc desc;
        Table.GetTextureSparseDesc(texture.Live, &desc);
        return desc;
    }

    /// <summary>
    /// <c>QueueBindSparseMemory</c>: binds (or, with a <c>default</c> memory, unbinds) tiles on
    /// <paramref name="queue"/>, after <paramref name="waits"/> and before <paramref name="signals"/>
    /// (their stages are ignored). Each tile at most once per call. Consecutive bindings of the same
    /// resource (on D3D12 also to the same memory) become one native operation, each of which has a
    /// fixed cost: keep a resource's bindings together. Externally synchronized with the queue's other
    /// work. No heap allocation.
    /// </summary>
    public void BindSparseMemory(NriQueue queue, ReadOnlySpan<NriSparseBufferMemoryBinding> buffers, ReadOnlySpan<NriSparseTextureMemoryBinding> textures,
        ReadOnlySpan<NriFenceSubmit> waits = default, ReadOnlySpan<NriFenceSubmit> signals = default)
    {
        var nativeBuffers = stackalloc BindSparseBufferMemoryDesc[buffers.Length];
        for (var i = 0; i < buffers.Length; i++) nativeBuffers[i] = buffers[i].ToNative();

        var nativeTextures = stackalloc BindSparseTextureMemoryDesc[textures.Length];
        for (var i = 0; i < textures.Length; i++) nativeTextures[i] = textures[i].ToNative();

        var waitDescs = stackalloc FenceSubmitDesc[waits.Length];
        for (var i = 0; i < waits.Length; i++) waitDescs[i] = waits[i].ToNative();

        var signalDescs = stackalloc FenceSubmitDesc[signals.Length];
        for (var i = 0; i < signals.Length; i++) signalDescs[i] = signals[i].ToNative();

        var desc = new BindSparseMemoryDesc
        {
            waitFences = waitDescs,
            waitFenceNum = (uint)waits.Length,
            buffers = nativeBuffers,
            bufferNum = (uint)buffers.Length,
            textures = nativeTextures,
            textureNum = (uint)textures.Length,
            signalFences = signalDescs,
            signalFenceNum = (uint)signals.Length,
        };
        NriException.Check(Table.QueueBindSparseMemory(queue.Raw, &desc), "QueueBindSparseMemory");
    }
}

/// <summary>
/// Tiles of a sparse buffer: <paramref name="Offset"/> and <paramref name="Size"/> in bytes, multiples
/// of <see cref="NriApi.SPARSE_TILE_SIZE"/> (the size may end at the end of the buffer), bound to
/// <paramref name="Memory"/> from <paramref name="MemoryOffset"/> (a multiple of the tile size), or
/// unbound when <paramref name="Memory"/> is <c>default</c>.
/// </summary>
public readonly unsafe record struct NriSparseBufferMemoryBinding(NriBuffer Buffer, ulong Offset, ulong Size, NriMemory Memory = default, ulong MemoryOffset = 0, bool SingleMemoryTile = false)
{
    internal BindSparseBufferMemoryDesc ToNative() => new()
    {
        buffer = Buffer.Live,
        offset = Offset,
        size = Size,
        memory = Memory.IsValid ? Memory.Live : null,
        memoryOffset = MemoryOffset,
        singleMemoryTile = SingleMemoryTile ? (byte)1 : (byte)0,
    };
}

/// <summary>
/// Tiles of a sparse texture: a region of a standard mip in texels, tile-aligned (or reaching the
/// mip's edge), or any packed mip for all packed mips of the layer, bound to consecutive tiles of
/// <paramref name="Memory"/> from <paramref name="MemoryOffset"/>, or unbound when
/// <paramref name="Memory"/> is <c>default</c>.
/// </summary>
public readonly unsafe record struct NriSparseTextureMemoryBinding(NriTexture Texture, TextureRegionDesc Region, NriMemory Memory = default, ulong MemoryOffset = 0, bool SingleMemoryTile = false)
{
    internal BindSparseTextureMemoryDesc ToNative() => new()
    {
        texture = Texture.Live,
        region = Region,
        memory = Memory.IsValid ? Memory.Live : null,
        memoryOffset = MemoryOffset,
        singleMemoryTile = SingleMemoryTile ? (byte)1 : (byte)0,
    };
}

public sealed unsafe partial class NriDevice
{
    private NriSparseExtension? _sparse;
    private bool _sparseProbed;

    /// <summary>The Sparse extension, or null when the device has no sparse resources (<c>tiers.sparseResources</c> 0).</summary>
    public NriSparseExtension? TrySparse
    {
        get
        {
            if (!_sparseProbed)
            {
                NriSparseExtension.TryAcquire(this, out var e);
                _sparse = e;
                _sparseProbed = true;
            }
            return _sparse;
        }
    }

    /// <summary>The Sparse extension. Throws <see cref="NriUnsupportedException"/> when absent.</summary>
    public NriSparseExtension Sparse =>
        TrySparse ?? throw new NriUnsupportedException("nriGetInterface(SparseInterface)");
}
