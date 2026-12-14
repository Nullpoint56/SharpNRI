// L3 — the Tiling extension (NRITiling.h, patch 0059 on next).
//
// Tiled resources (D3D12 reserved resources, Vulkan sparse residency): buffers and textures created
// with BufferUsageBits.TILED / TextureUsageBits.TILED have no memory behind them; tiles of
// NriApi.TILE_SIZE bytes are bound to and unbound from NriMemory on a queue, ordered with fences
// like a submission. Textures are TEXTURE_2D (TEXTURE_3D at tiers.tiledResources >= 3), one layer,
// one sample, a format with FormatSupportBits.TILED; mips below TextureTilingDesc.standardMipNum bind by tile-aligned
// regions, the rest (the packed mips) as one unit. Memory for tiles is AllocateMemory with the type
// of GetBufferMemoryDesc / GetTextureMemoryDesc of a tiled resource in DEVICE memory; one NriMemory
// holds tiles of many resources (tiers.memory 0: of one category only).
//
// The binding does not track which tiles live in which memory: freeing memory that tiles are still
// bound to is undefined, as in C++. Available when tiers.tiledResources != 0; Vulkan needs a queue
// family with sparse binding (QueueBindTiles answers UNSUPPORTED otherwise).

using SharpNRI.Interop;
using SharpNRI.Native;

namespace SharpNRI;

/// <summary>NRI's <c>TilingInterface</c>. Acquire through <see cref="NriDevice.Tiling"/>.</summary>
public sealed unsafe class NriTilingExtension
{
    internal readonly TilingInterface Table;

    internal NriTilingExtension(NriDevice device, in TilingInterface table)
    {
        Device = device;
        Table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriTilingExtension? extension)
    {
        if (InterfaceTable.TryAcquire<TilingInterface>(device.Raw, "TilingInterface", out var table))
        {
            extension = new NriTilingExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    /// <summary><c>GetTextureTiling</c>: the tile shape in texels, the standard and packed mips, and the packed mips' tile count.</summary>
    public TextureTilingDesc GetTextureTiling(NriTexture texture)
    {
        TextureTilingDesc desc;
        Table.GetTextureTiling(texture.Live, &desc);
        return desc;
    }

    /// <summary>
    /// <c>QueueBindTiles</c>: binds (or, with a <c>default</c> memory, unbinds) tiles on
    /// <paramref name="queue"/>, after <paramref name="waits"/> and before <paramref name="signals"/>
    /// (their stages are ignored). Externally synchronized with the queue's other work. No heap allocation.
    /// </summary>
    public void BindTiles(NriQueue queue, ReadOnlySpan<NriBufferTileBinding> buffers, ReadOnlySpan<NriTextureTileBinding> textures,
        ReadOnlySpan<NriFenceSubmit> waits = default, ReadOnlySpan<NriFenceSubmit> signals = default)
    {
        var nativeBuffers = stackalloc BufferTileBindingDesc[buffers.Length];
        for (var i = 0; i < buffers.Length; i++) nativeBuffers[i] = buffers[i].ToNative();

        var nativeTextures = stackalloc TextureTileBindingDesc[textures.Length];
        for (var i = 0; i < textures.Length; i++) nativeTextures[i] = textures[i].ToNative();

        var waitDescs = stackalloc FenceSubmitDesc[waits.Length];
        for (var i = 0; i < waits.Length; i++) waitDescs[i] = waits[i].ToNative();

        var signalDescs = stackalloc FenceSubmitDesc[signals.Length];
        for (var i = 0; i < signals.Length; i++) signalDescs[i] = signals[i].ToNative();

        var desc = new BindTilesDesc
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
        NriException.Check(Table.QueueBindTiles(queue.Raw, &desc), "QueueBindTiles");
    }
}

/// <summary>
/// Tiles of a tiled buffer: <paramref name="Offset"/> and <paramref name="Size"/> in bytes, multiples
/// of <see cref="NriApi.TILE_SIZE"/> (the size may end at the end of the buffer), bound to
/// <paramref name="Memory"/> from <paramref name="MemoryOffset"/> (a multiple of the tile size), or
/// unbound when <paramref name="Memory"/> is <c>default</c>.
/// </summary>
public readonly unsafe record struct NriBufferTileBinding(NriBuffer Buffer, ulong Offset, ulong Size, NriMemory Memory = default, ulong MemoryOffset = 0, bool SingleMemoryTile = false)
{
    internal BufferTileBindingDesc ToNative() => new()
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
/// Tiles of a tiled texture: a region of a standard mip in texels, tile-aligned (or reaching the
/// mip's edge), or any packed mip for all packed mips, bound to consecutive tiles of
/// <paramref name="Memory"/> from <paramref name="MemoryOffset"/>, or unbound when
/// <paramref name="Memory"/> is <c>default</c>.
/// </summary>
public readonly unsafe record struct NriTextureTileBinding(NriTexture Texture, TextureRegionDesc Region, NriMemory Memory = default, ulong MemoryOffset = 0, bool SingleMemoryTile = false)
{
    internal TextureTileBindingDesc ToNative() => new()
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
    private NriTilingExtension? _tiling;
    private bool _tilingProbed;

    /// <summary>The Tiling extension, or null when the device has no tiled resources (<c>tiers.tiledResources</c> 0).</summary>
    public NriTilingExtension? TryTiling
    {
        get
        {
            if (!_tilingProbed)
            {
                NriTilingExtension.TryAcquire(this, out var e);
                _tiling = e;
                _tilingProbed = true;
            }
            return _tiling;
        }
    }

    /// <summary>The Tiling extension. Throws <see cref="NriUnsupportedException"/> when absent.</summary>
    public NriTilingExtension Tiling =>
        TryTiling ?? throw new NriUnsupportedException("nriGetInterface(TilingInterface)");
}
