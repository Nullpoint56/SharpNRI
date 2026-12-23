// Sparse resources (NRISparse.h): buffers and textures created without memory, whose 64 KiB tiles
// are bound to memory on a queue by QueueBindSparseMemory, ordered with fences. Every
// result is read back byte for byte; the binding's fence is waited on by the work that uses the
// tiles (Vulkan does not order sparse binding with later submissions by itself).

using System.Runtime.InteropServices;
using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;
using static SharpNRI.Tests.GpuWork;

namespace SharpNRI.Tests;

public sealed class SparseTests
{
    private const ulong Tile = NriApi.SPARSE_TILE_SIZE;

    /// <summary>The interface is there exactly when the device reports a sparse resources tier.</summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void The_interface_is_available_exactly_with_a_sparse_resources_tier(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);

        var tier = device.Desc.tiers.sparseResources;
        var rgba8 = device.GetFormatSupport(Format.RGBA8_UNORM);
        var features = device.Desc.features;
        Record($"{backend}: tiers.sparseResources = {tier}, sparseBindingOnCompute {features.sparseBindingOnCompute}, sparseBindingOnCopy {features.sparseBindingOnCopy}, RGBA8_UNORM {rgba8}");
        Assert.Equal(tier != 0, device.TrySparse is not null);
        Assert.Equal(tier != 0, (rgba8 & FormatSupportBits.SPARSE) != 0);
        Assert.True(tier != 0 || (features.sparseBindingOnCompute == 0 && features.sparseBindingOnCopy == 0), $"{backend}: queue features without a tier");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    public static TheoryData<Backend, QueueType> GpuBackendsAndBindingQueues
    {
        get
        {
            var data = new TheoryData<Backend, QueueType>();
            foreach (var api in NriTestDevice.GpuBackends)
                foreach (var queueType in new[] { QueueType.COMPUTE, QueueType.COPY })
                    data.Add(new Backend(api), queueType);
            return data;
        }
    }

    /// <summary>
    /// Tiles bound on a COMPUTE or COPY queue (where <c>features.sparseBindingOnCompute</c> /
    /// <c>sparseBindingOnCopy</c> says so) are used on the GRAPHICS queue after its fence: a buffer tile
    /// written and read back there holds the bytes.
    /// </summary>
    [Theory]
    [MemberData(nameof(GpuBackendsAndBindingQueues))]
    public void Tiles_bound_on_a_compute_or_copy_queue_serve_the_graphics_queue(Backend backend, QueueType queueType)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages, b => b.QueueFamilies = [new NriQueueFamily(QueueType.GRAPHICS), new NriQueueFamily(QueueType.COMPUTE), new NriQueueFamily(QueueType.COPY)]);
        var sparse = RequireSparse(device, 1);
        var supported = queueType == QueueType.COMPUTE ? device.Desc.features.sparseBindingOnCompute : device.Desc.features.sparseBindingOnCopy;
        Assert.SkipWhen(supported == 0, $"{backend}: features.sparseBindingOn{(queueType == QueueType.COMPUTE ? "Compute" : "Copy")} = 0");
        Assert.SkipWhen(device.Desc.adapterDesc.queueNum[(int)queueType] == 0, $"{backend}: adapterDesc.queueNum[{queueType}] = 0");

        using var buffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = Tile });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseBufferMemoryDesc(buffer).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        var pattern = Pattern(17, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(queueType), [new NriSparseBufferMemoryBinding(buffer, 0, Tile, memory)], [], signals: [new NriFenceSubmit(fence, 1)]);
        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.CopyBuffer(buffer, 0, upload, 0, Tile);
            cmd.Barrier(new NriBufferBarrier(buffer, CopyDestination, CopySource));
            cmd.CopyBuffer(readback, 0, buffer, 0, Tile);
        });

        Assert.True(readback.Map().SequenceEqual(pattern), $"{backend}: the tile bound on the {queueType} queue does not hold the bytes");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Tile 1 of buffer A and tile 3 of buffer B bound to the same memory tile: bytes copied into A
    /// there are read back through B, so both name that memory and nothing else.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Buffer_tiles_bound_to_one_memory_tile_share_its_bytes(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var a = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 4 * Tile });
        using var b = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 4 * Tile });
        Assert.NotEqual(0UL, a.DeviceAddress); // a sparse buffer has an address without memory bound as a whole
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * Tile, type = device.Sparse.GetSparseBufferMemoryDesc(a).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        var pattern = Pattern(7, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(a, Tile, Tile, memory, Tile), new NriSparseBufferMemoryBinding(b, 3 * Tile, Tile, memory, Tile)], [], signals: [new NriFenceSubmit(fence, 1)]);
        // Two submissions: NVIDIA's Vulkan driver (621.14) returns stale data through one sparse alias after a
        // write through another in the same command buffer, despite the barriers the spec asks for
        // (oddities: Memory and resources); D3D12 and two submissions are correct
        SubmitAfter(device, fence, 1, cmd => cmd.CopyBuffer(a, Tile, upload, 0, Tile));
        SubmitAfter(device, fence, 2, cmd => cmd.CopyBuffer(readback, 0, b, 3 * Tile, Tile));

        Assert.True(readback.Map().SequenceEqual(pattern), $"{backend}: buffer B's tile 3 does not hold what was copied into buffer A's tile 1");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Unbinding a tile at tier 2: a buffer tile holding bytes, unbound, reads back as zeros, and
    /// bound again to the same memory it reads back the bytes.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void An_unbound_buffer_tile_reads_zero_and_its_memory_keeps_the_bytes(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 2);

        using var buffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 2 * Tile });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseBufferMemoryDesc(buffer).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 2 * Tile });
        var pattern = Pattern(11, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(buffer, 0, Tile, memory)], [], signals: [new NriFenceSubmit(fence, 1)]);
        SubmitAfter(device, fence, 1, cmd => cmd.CopyBuffer(buffer, 0, upload, 0, Tile));

        sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(buffer, 0, Tile)], [], waits: [new NriFenceSubmit(fence, 2)], signals: [new NriFenceSubmit(fence, 3)]);
        SubmitAfter(device, fence, 3, cmd => cmd.CopyBuffer(readback, 0, buffer, 0, Tile));

        sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(buffer, 0, Tile, memory)], [], waits: [new NriFenceSubmit(fence, 4)], signals: [new NriFenceSubmit(fence, 5)]);
        SubmitAfter(device, fence, 5, cmd => cmd.CopyBuffer(readback, Tile, buffer, 0, Tile));

        var bytes = readback.Map();
        Assert.True(bytes[..(int)Tile].IndexOfAnyExcept((byte)0) < 0, $"{backend}: the unbound tile does not read zero");
        Assert.True(bytes[(int)Tile..].SequenceEqual(pattern), $"{backend}: the tile bound again does not read its memory's bytes");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// A 512 x 512 RGBA8 texture with 10 mips: tiles are 128 x 128 texels (64 KiB of 4-byte
    /// texels). One tile of mip 0 and the tiles of mip 9 bound to memory hold what is uploaded
    /// there: a 128 x 128 block of mip 0 and the 1 x 1 mip 9. Mip 9 is bound as a packed mip where
    /// the device packs it (NVIDIA: mips from 64 x 64 down, in one tile), as a one-tile standard mip
    /// where it does not (lavapipe: no packed mips).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_sparse_texture_holds_data_in_bound_tiles_of_its_first_and_last_mip(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        const ushort size = 512, mipNum = 10;
        using var texture = device.Sparse.CreateSparseTexture(new TextureDesc
        {
            type = TextureType.TEXTURE_2D,
            usage = TextureUsageBits.SHADER_RESOURCE,
            format = Format.RGBA8_UNORM,
            width = size,
            height = size,
            depth = 1,
            mipNum = mipNum,
            layerNum = 1,
            sampleNum = 1,
        });
        var desc = sparse.GetTextureSparseDesc(texture);
        Record($"{backend}: tile {desc.tileWidth} x {desc.tileHeight} x {desc.tileDepth}, standard mips {desc.standardMipNum}, packed mips {desc.packedMipNum} in {desc.packedTileNum} tile(s)");
        Assert.Equal((128, 128, 1), ((int)desc.tileWidth, (int)desc.tileHeight, (int)desc.tileDepth));
        Assert.Equal(mipNum, desc.standardMipNum + desc.packedMipNum);
        Assert.InRange(desc.standardMipNum, 1, mipNum);
        Assert.True(desc.packedMipNum == 0 ? desc.packedTileNum == 0 : desc.packedTileNum is >= 1 and <= 16, $"{backend}: {desc.packedTileNum} tile(s) for {desc.packedMipNum} packed mip(s)");
        var lastIsPacked = mipNum - 1 >= desc.standardMipNum;
        var lastTiles = lastIsPacked ? desc.packedTileNum : 1u;

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = (1 + lastTiles) * Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });

        var alignment = device.Desc.memoryAlignment;
        var block = new TextureRegionDesc { x = 128, y = 0, width = 128, height = 128, depth = 1 };
        var last = new TextureRegionDesc { width = 1, height = 1, depth = 1, mipOffset = mipNum - 1 };
        var blockLayout = new TextureDataLayoutDesc { rowPitch = 128 * 4, slicePitch = (uint)Tile };
        var lastLayout = new TextureDataLayoutDesc { offset = Align(Tile, alignment.uploadBufferTextureSlice), rowPitch = (uint)Align(4, alignment.uploadBufferTextureRow) };
        lastLayout.slicePitch = (uint)Align(lastLayout.rowPitch, alignment.uploadBufferTextureSlice);
        var total = lastLayout.offset + lastLayout.slicePitch;

        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = total });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = total });
        var blockBytes = Pattern(13, (int)Tile);
        byte[] lastBytes = [0x12, 0x34, 0x56, 0x78];
        var mapped = upload.Map();
        blockBytes.CopyTo(mapped);
        lastBytes.CopyTo(mapped[(int)lastLayout.offset..]);
        upload.Unmap();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var fence = device.CreateFence();
        NriSparseTextureMemoryBinding[] bindings =
        [
            new(texture, block with { mipOffset = 0 }, memory),
            new(texture, lastIsPacked ? new TextureRegionDesc { mipOffset = desc.standardMipNum } : last, memory, Tile),
        ];
        sparse.BindSparseMemory(queue, [], bindings, signals: [new NriFenceSubmit(fence, 1)]);
        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, Undefined, TextureCopyDestination));
            cmd.UploadBufferToTexture(texture, block, upload, blockLayout);
            cmd.UploadBufferToTexture(texture, last, upload, lastLayout);
            cmd.Barrier(new NriTextureBarrier(texture, TextureCopyDestination, TextureCopySource));
            cmd.ReadbackTextureToBuffer(readback, blockLayout, texture, block);
            cmd.ReadbackTextureToBuffer(readback, lastLayout, texture, last);
        });

        var read = readback.Map();
        Assert.True(read[..(int)Tile].SequenceEqual(blockBytes), $"{backend}: the bound tile of mip 0 does not hold the uploaded block");
        Assert.True(read.Slice((int)lastLayout.offset, 4).SequenceEqual(lastBytes), $"{backend}: mip 9 does not hold the uploaded texel");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// NRI validation: a sparse texture is never bound to memory as a whole, and a region of a
    /// standard mip starts at a tile.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Validation_refuses_whole_memory_binding_and_a_region_off_the_tile_grid(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var texture = device.Sparse.CreateSparseTexture(new TextureDesc { type = TextureType.TEXTURE_2D, usage = TextureUsageBits.SHADER_RESOURCE, format = Format.RGBA8_UNORM, width = 512, height = 512, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1 });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 16 * Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });

        var whole = Assert.Throws<NriException>(() => device.Legacy.BindTextureMemory(texture, memory));
        Assert.Equal(Result.INVALID_ARGUMENT, whole.Result);
        Assert.Contains("is sparse", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        var offGrid = Assert.Throws<NriException>(() => sparse.BindSparseMemory(queue, [], [new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc { x = 64, width = 128, height = 128, depth = 1 }, memory)]));
        Assert.Equal(Result.INVALID_ARGUMENT, offGrid.Result);
        Assert.Contains("must start at a tile", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();
    }

    /// <summary>
    /// A 2D array with two layers and three mips, all standard (128 x 128 tiles, no packed mips):
    /// a tile of layer 1 bound to memory holds what is uploaded to layer 1 there.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_sparse_array_layer_holds_data_in_its_own_tiles(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var texture = device.Sparse.CreateSparseTexture(Sparse2D(512, 512, 3, 2));
        var desc = sparse.GetTextureSparseDesc(texture);
        Record($"{backend}: 512 x 512 x 3 mips x 2 layers: standard mips {desc.standardMipNum}, packed mips {desc.packedMipNum}");
        Assert.Equal(3, (int)desc.standardMipNum);

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        var region = new TextureRegionDesc { x = 128, y = 256, width = 128, height = 128, depth = 1, layerOffset = 1 };
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, region, memory)], signals: [new NriFenceSubmit(fence, 1)]);

        var block = Pattern(19, (int)Tile);
        ulong value = 1;
        Assert.True(UploadThenRead(device, fence, ref value, texture, region, region, block, 128, 128, 1).SequenceEqual(block), $"{backend}: layer 1's tile does not hold the block");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Tier 4: a 2D array whose small mips are packed binds the packed mips of each layer on their
    /// own: layer 1's packed mips bound to memory hold the 1 x 1 mip 9 uploaded to layer 1.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Packed_mips_of_an_array_layer_are_bound_per_layer(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 4);

        using var texture = device.Sparse.CreateSparseTexture(Sparse2D(512, 512, 10, 2));
        var desc = sparse.GetTextureSparseDesc(texture);
        Record($"{backend}: 512 x 512 x 10 mips x 2 layers: standard mips {desc.standardMipNum}, packed mips {desc.packedMipNum} in {desc.packedTileNum} tile(s) per layer");
        Assert.SkipWhen(desc.packedMipNum == 0, $"{backend}: no packed mips for this texture");

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = desc.packedTileNum * Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc { mipOffset = desc.standardMipNum, layerOffset = 1 }, memory)], signals: [new NriFenceSubmit(fence, 1)]);

        var last = new TextureRegionDesc { width = 1, height = 1, depth = 1, mipOffset = 9, layerOffset = 1 };
        byte[] texel = [0x9A, 0xBC, 0xDE, 0xF0];
        ulong value = 1;
        Assert.True(UploadThenRead(device, fence, ref value, texture, last, last, texel, 1, 1, 1).SequenceEqual(texel), $"{backend}: layer 1's packed mip 9 does not hold the texel");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Tier 4: the packed mips of two layers bound in one call, each to its own memory (consecutive
    /// bindings of one texture: D3D12 binds them in one native call, Vulkan in one bind info): the
    /// 1 x 1 mip 9 uploaded to each layer reads back from that layer.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Packed_mips_of_two_layers_bound_in_one_call_each_hold_their_texel(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 4);

        using var texture = device.Sparse.CreateSparseTexture(Sparse2D(512, 512, 10, 2));
        var desc = sparse.GetTextureSparseDesc(texture);
        Assert.SkipWhen(desc.packedMipNum == 0, $"{backend}: no packed mips for this texture");

        // Layer 0 on the second half of the memory, layer 1 on the first
        var packed = desc.packedTileNum * Tile;
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * packed, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [],
            [
                new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc { mipOffset = desc.standardMipNum }, memory, packed),
                new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc { mipOffset = desc.standardMipNum, layerOffset = 1 }, memory),
            ],
            signals: [new NriFenceSubmit(fence, 1)]);

        var alignment = device.Desc.memoryAlignment;
        var layout = new TextureDataLayoutDesc { rowPitch = (uint)Align(4, alignment.uploadBufferTextureRow) };
        layout.slicePitch = (uint)Align(layout.rowPitch, alignment.uploadBufferTextureSlice);
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = 2UL * layout.slicePitch });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 2UL * layout.slicePitch });
        byte[][] texels = [[0x9A, 0xBC, 0xDE, 0xF0], [0x12, 0x34, 0x56, 0x78]];
        var mapped = upload.Map();
        for (var layer = 0; layer < 2; layer++)
            texels[layer].CopyTo(mapped[(int)(layer * layout.slicePitch)..]);
        upload.Unmap();
        static TextureRegionDesc Mip9(ushort layer) => new() { width = 1, height = 1, depth = 1, mipOffset = 9, layerOffset = layer };

        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, Undefined, TextureCopyDestination));
            for (ushort layer = 0; layer < 2; layer++)
                cmd.UploadBufferToTexture(texture, Mip9(layer), upload, layout with { offset = layer * layout.slicePitch });
        });
        SubmitAfter(device, fence, 2, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, TextureCopyDestination, TextureCopySource));
            for (ushort layer = 0; layer < 2; layer++)
                cmd.ReadbackTextureToBuffer(readback, layout with { offset = layer * layout.slicePitch }, texture, Mip9(layer));
        });

        var read = readback.Map();
        for (var layer = 0; layer < 2; layer++)
            Assert.True(read.Slice((int)(layer * layout.slicePitch), 4).SequenceEqual(texels[layer]), $"{backend}: layer {layer}'s packed mip 9 does not hold its texel");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// <c>singleMemoryTile</c>: the 2 x 2 tiles of a 256 x 256 region all take one memory tile, so a
    /// block uploaded to the first tile reads back from the last; three buffer tiles likewise. The
    /// write and the read are in separate submissions (NVIDIA Vulkan: oddities, Memory and resources).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Tiles_bound_to_a_single_memory_tile_all_show_it(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);
        var queue = device.GetQueue(QueueType.GRAPHICS);

        using var texture = device.Sparse.CreateSparseTexture(Sparse2D(512, 512, 1, 1));
        using var textureMemory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var buffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 3 * Tile });
        using var bufferMemory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseBufferMemoryDesc(buffer).type });
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(queue,
            [new NriSparseBufferMemoryBinding(buffer, 0, 3 * Tile, bufferMemory, 0, SingleMemoryTile: true)],
            [new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc { width = 256, height = 256, depth = 1 }, textureMemory, 0, SingleMemoryTile: true)],
            signals: [new NriFenceSubmit(fence, 1)]);

        var block = Pattern(23, (int)Tile);
        ulong value = 1;
        var first = new TextureRegionDesc { width = 128, height = 128, depth = 1 };
        var lastTile = new TextureRegionDesc { x = 128, y = 128, width = 128, height = 128, depth = 1 };
        Assert.True(UploadThenRead(device, fence, ref value, texture, first, lastTile, block, 128, 128, 1).SequenceEqual(block), $"{backend}: the last tile of the region does not show the first");

        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        block.CopyTo(upload.Map());
        upload.Unmap();
        SubmitAfter(device, fence, value++, cmd => cmd.CopyBuffer(buffer, 0, upload, 0, Tile));
        SubmitAfter(device, fence, value++, cmd => cmd.CopyBuffer(readback, 0, buffer, 2 * Tile, Tile));
        Assert.True(readback.Map().SequenceEqual(block), $"{backend}: buffer tile 2 does not show tile 0");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// A reserved resource created outside the wrapper is sparse when wrapped as one: D3D12 by
    /// ("reserved"), Vulkan by its create flags. The wrapped texture reports the same tiling, and a tile
    /// bound through it holds what is uploaded through it; the wrapped buffer is sparse too.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_wrapped_reserved_resource_is_sparse_and_binds_through_the_wrapper(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var original = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        using var originalBuffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 2 * Tile });
        const uint sparseFlags = 0x1 | 0x2 | 0x4; // SPARSE_BINDING | SPARSE_RESIDENCY | SPARSE_ALIASED (images and buffers alike)
        NriTexture wrapped;
        NriBuffer wrappedBuffer;
        if (backend.Api == GraphicsAPI.VK)
        {
            wrapped = device.WrapperVK.CreateTextureVK(new TextureVKDesc
            {
                vkImage = original.GetNativeObject(),
                vkFormat = 37, // VK_FORMAT_R8G8B8A8_UNORM
                vkImageType = 1, // VK_IMAGE_TYPE_2D
                vkImageUsageFlags = 0x1 | 0x2 | 0x4, // TRANSFER_SRC | TRANSFER_DST | SAMPLED
                width = 256, height = 256, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1,
                vkImageCreateFlags = sparseFlags,
            });
            wrappedBuffer = device.WrapperVK.CreateBufferVK(originalBuffer.GetNativeObject(), 2 * Tile, vkBufferCreateFlags: sparseFlags);
        }
        else
        {
            wrapped = device.WrapperD3D12.CreateTextureD3D12((nint)original.GetNativeObject(), reserved: true);
            wrappedBuffer = device.WrapperD3D12.CreateBufferD3D12((nint)originalBuffer.GetNativeObject(), reserved: true);
        }

        try
        {
            Assert.True((wrapped.Desc.usage & TextureUsageBits.SPARSE) != 0, $"{backend}: the wrapped texture is not SPARSE ({wrapped.Desc.usage})");
            Assert.True((wrappedBuffer.Desc.usage & BufferUsageBits.SPARSE) != 0, $"{backend}: the wrapped buffer is not SPARSE ({wrappedBuffer.Desc.usage})");
            Assert.Equal(sparse.GetTextureSparseDesc(original), sparse.GetTextureSparseDesc(wrapped));

            using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseTextureMemoryDesc(original).type });
            using var fence = device.CreateFence();
            var region = new TextureRegionDesc { x = 128, width = 128, height = 128, depth = 1 };
            sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(wrapped, region, memory)], signals: [new NriFenceSubmit(fence, 1)]);

            var block = Pattern(29, (int)Tile);
            ulong value = 1;
            Assert.True(UploadThenRead(device, fence, ref value, wrapped, region, region, block, 128, 128, 1).SequenceEqual(block), $"{backend}: the tile bound through the wrapper does not hold the block");
        }
        finally
        {
            wrappedBuffer.Dispose();
            wrapped.Dispose();
        }
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// A 514 x 258 BC1 mip ends 2 texels into its last blocks (512 x 256 tiles): the tile in its corner is
    /// bound by its real size, 2 x 2, the only one Vulkan takes, and holds the block uploaded there.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_tile_at_a_mip_edge_inside_a_block_is_bound_by_its_real_size(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);
        var support = device.GetFormatSupport(Format.BC1_RGBA_UNORM);
        Assert.SkipWhen((support & FormatSupportBits.SPARSE) == 0, $"{backend}: BC1_RGBA_UNORM without FormatSupportBits.SPARSE ({support})");

        using var texture = sparse.CreateSparseTexture(Sparse2D(514, 258, 1, 1) with { format = Format.BC1_RGBA_UNORM });
        var desc = sparse.GetTextureSparseDesc(texture);
        Assert.SkipWhen((desc.tileWidth, desc.tileHeight) == (128, 64), $"{backend}: the driver's sparse granularity of BC1 is 128 x 64, a 64 KiB tile in blocks instead of texels (lavapipe)");
        Assert.Equal((512, 256, 1), ((int)desc.tileWidth, (int)desc.tileHeight, (int)desc.standardMipNum));

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        var corner = new TextureRegionDesc { x = 512, y = 256, width = 2, height = 2, depth = 1 };
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, corner, memory)], signals: [new NriFenceSubmit(fence, 1)]);

        var block = Pattern(41, 8); // one BC1 block, as many bytes as 2 x 1 RGBA8 texels
        ulong value = 1;
        Assert.Equal(block, UploadThenRead(device, fence, ref value, texture, corner, corner, block, 2, 1, 1));
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Tier 3 with <c>FormatSupportBits.SPARSE_3D</c>: a 64 x 64 x 64 RGBA8 3D texture has 32 x 32 x 16
    /// tiles (64 KiB); one tile bound to memory holds the 32 x 32 x 16 block uploaded there.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_sparse_3D_texture_holds_data_in_a_bound_tile(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 3);
        var support = device.GetFormatSupport(Format.RGBA8_UNORM);
        Assert.True((support & FormatSupportBits.SPARSE_3D) != 0, $"{backend}: tier 3 without FormatSupportBits.SPARSE_3D for RGBA8_UNORM ({support})");

        using var texture = device.Sparse.CreateSparseTexture(new TextureDesc { type = TextureType.TEXTURE_3D, usage = TextureUsageBits.SHADER_RESOURCE, format = Format.RGBA8_UNORM, width = 64, height = 64, depth = 64, mipNum = 1, layerNum = 1, sampleNum = 1 });
        var desc = sparse.GetTextureSparseDesc(texture);
        Record($"{backend}: 64 x 64 x 64 RGBA8 3D: tile {desc.tileWidth} x {desc.tileHeight} x {desc.tileDepth}");
        Assert.Equal((32, 32, 16), ((int)desc.tileWidth, (int)desc.tileHeight, (int)desc.tileDepth));

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        var region = new TextureRegionDesc { x = 32, y = 0, z = 16, width = 32, height = 32, depth = 16 };
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, region, memory)], signals: [new NriFenceSubmit(fence, 1)]);

        var block = Pattern(31, (int)Tile);
        ulong value = 1;
        Assert.True(UploadThenRead(device, fence, ref value, texture, region, region, block, 32, 32, 16).SequenceEqual(block), $"{backend}: the 3D tile does not hold the block");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// A 64 x 64 RGBA8 texture is smaller than a tile, so every mip is packed: no standard mips, a
    /// tile shape that may be 0 (D3D12 documents 0, reports 128 x 128 on NVIDIA), and the packed
    /// mips bound by naming mip 0 hold mip 0's upload.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_texture_with_every_mip_packed_binds_them_together(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var texture = device.Sparse.CreateSparseTexture(Sparse2D(64, 64, 7, 1));
        var desc = sparse.GetTextureSparseDesc(texture);
        Record($"{backend}: 64 x 64 x 7 mips: standard mips {desc.standardMipNum}, packed mips {desc.packedMipNum} in {desc.packedTileNum} tile(s), tile {desc.tileWidth} x {desc.tileHeight}");
        Assert.SkipWhen(desc.standardMipNum != 0, $"{backend}: {desc.standardMipNum} standard mip(s) for a texture smaller than a tile");

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = desc.packedTileNum * Tile, type = device.Sparse.GetSparseTextureMemoryDesc(texture).type });
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, new TextureRegionDesc(), memory)], signals: [new NriFenceSubmit(fence, 1)]);

        var mip0 = new TextureRegionDesc { width = 64, height = 64, depth = 1 };
        var block = Pattern(37, 64 * 64 * 4);
        ulong value = 1;
        Assert.True(UploadThenRead(device, fence, ref value, texture, mip0, mip0, block, 64, 64, 1).SequenceEqual(block), $"{backend}: packed mip 0 does not hold the upload");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// A buffer of one and a half tiles bound whole (WHOLE_SIZE): the last, partial tile is bound too (Vulkan:
    /// up to the sparse block size), and bytes copied into it read back.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_buffer_with_a_partial_last_tile_binds_it(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        const ulong size = Tile + Tile / 2;
        using var buffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = size });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * Tile, type = device.Sparse.GetSparseBufferMemoryDesc(buffer).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile / 2 });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile / 2 });
        var bytes = Pattern(41, (int)(Tile / 2));
        bytes.CopyTo(upload.Map());
        upload.Unmap();

        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [new NriSparseBufferMemoryBinding(buffer, 0, NriApi.WHOLE_SIZE, memory)], [], signals: [new NriFenceSubmit(fence, 1)]);
        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.CopyBuffer(buffer, Tile, upload, 0, Tile / 2);
            cmd.Barrier(new NriBufferBarrier(buffer, CopyDestination, CopySource));
            cmd.CopyBuffer(readback, 0, buffer, Tile, Tile / 2);
        });

        Assert.True(readback.Map().SequenceEqual(bytes), $"{backend}: the partial last tile does not hold the bytes");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>NRI validation: a tile bound twice in one call, and memory outside DEVICE, are refused.</summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Validation_refuses_a_tile_bound_twice_in_one_call_and_host_memory(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);
        var queue = device.GetQueue(QueueType.GRAPHICS);

        using var buffer = device.Sparse.CreateSparseBuffer(new BufferDesc { size = 4 * Tile });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * Tile, type = device.Sparse.GetSparseBufferMemoryDesc(buffer).type });

        var twice = Assert.Throws<NriException>(() => sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(buffer, 0, 2 * Tile, memory), new NriSparseBufferMemoryBinding(buffer, Tile, Tile)], []));
        Assert.Equal(Result.INVALID_ARGUMENT, twice.Result);
        Assert.Contains("overlaps", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();

        using var host = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = device.GetBufferMemoryDesc(new BufferDesc { size = Tile }, MemoryLocation.HOST_UPLOAD).type });
        var hostMemory = Assert.Throws<NriException>(() => sparse.BindSparseMemory(queue, [new NriSparseBufferMemoryBinding(buffer, 0, Tile, host)], []));
        Assert.Equal(Result.INVALID_ARGUMENT, hostMemory.Result);
        Assert.Contains("'DEVICE' memory", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();
    }

    /// <summary>
    /// The tiles of a region take consecutive memory tiles in x, then y order: texture A's 2 x 2 tile
    /// region bound to memory tiles 0-3, texture B's tile (0, 0) to memory tile 1, so a block uploaded
    /// to A's tile (1, 0) reads back from B (same format and size; separate submissions).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_region_takes_consecutive_memory_tiles_in_x_then_y_order(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var a = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        using var b = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 4 * Tile, type = device.Sparse.GetSparseTextureMemoryDesc(a).type });
        using var fence = device.CreateFence();
        var tileOfB = new TextureRegionDesc { width = 128, height = 128, depth = 1 };
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [],
            [new NriSparseTextureMemoryBinding(a, new TextureRegionDesc { width = 256, height = 256, depth = 1 }, memory), new NriSparseTextureMemoryBinding(b, tileOfB, memory, Tile)],
            signals: [new NriFenceSubmit(fence, 1)]);

        var block = Pattern(43, (int)Tile);
        var layout = new TextureDataLayoutDesc { rowPitch = 128 * 4, slicePitch = (uint)Tile };
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        block.CopyTo(upload.Map());
        upload.Unmap();
        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.Barrier([], [], [new NriTextureBarrier(a, Undefined, TextureCopyDestination), new NriTextureBarrier(b, Undefined, TextureCopySource)]);
            cmd.UploadBufferToTexture(a, new TextureRegionDesc { x = 128, width = 128, height = 128, depth = 1 }, upload, layout);
        });
        SubmitAfter(device, fence, 2, cmd => cmd.ReadbackTextureToBuffer(readback, layout, b, tileOfB));

        Assert.True(readback.Map().SequenceEqual(block), $"{backend}: texture B's tile on memory tile 1 does not show texture A's tile (1, 0)");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Bindings of one texture's tiles to scattered memory tiles, one binding per tile and the run
    /// broken by another texture, land where each says (D3D12 merges a run of consecutive bindings of
    /// one resource to one memory into one native call): texture C, bound to the memory in x, y order,
    /// shows A's tiles in the memory order the bindings chose (separate submissions).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Scattered_single_tile_bindings_each_land_on_their_memory_tile(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var a = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        using var b = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        using var c = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        var type = device.Sparse.GetSparseTextureMemoryDesc(a).type;
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 4 * Tile, type = type });
        using var other = device.AllocateMemory(new AllocateMemoryDesc { size = 4 * Tile, type = type });
        using var fence = device.CreateFence();
        static TextureRegionDesc TileAt(ushort x, ushort y) => new() { x = (ushort)(x * 128), y = (ushort)(y * 128), width = 128, height = 128, depth = 1 };
        var whole = new TextureRegionDesc { width = 256, height = 256, depth = 1 };

        // A's tile (x, y) -> memory tile: (0, 0) -> 3, (1, 0) -> 0, then B, then (0, 1) -> 2, (1, 1) -> 1
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [],
            [
                new NriSparseTextureMemoryBinding(a, TileAt(0, 0), memory, 3 * Tile),
                new NriSparseTextureMemoryBinding(a, TileAt(1, 0), memory, 0),
                new NriSparseTextureMemoryBinding(b, whole, other),
                new NriSparseTextureMemoryBinding(a, TileAt(0, 1), memory, 2 * Tile),
                new NriSparseTextureMemoryBinding(a, TileAt(1, 1), memory, Tile),
            ],
            signals: [new NriFenceSubmit(fence, 1)]);
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(c, whole, memory)], waits: [new NriFenceSubmit(fence, 1)], signals: [new NriFenceSubmit(fence, 2)]);

        var layout = new TextureDataLayoutDesc { rowPitch = 128 * 4, slicePitch = (uint)Tile };
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = 4 * Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 4 * Tile });
        var mapped = upload.Map();
        for (var t = 0; t < 4; t++)
            Pattern(50 + t, (int)Tile).CopyTo(mapped[(int)((ulong)t * Tile)..]);
        upload.Unmap();

        // Pattern 50 + t goes to A's tile t in x, y order
        SubmitAfter(device, fence, 2, cmd =>
        {
            cmd.Barrier([], [], [new NriTextureBarrier(a, Undefined, TextureCopyDestination), new NriTextureBarrier(c, Undefined, TextureCopySource)]);
            for (ushort t = 0; t < 4; t++)
                cmd.UploadBufferToTexture(a, TileAt((ushort)(t % 2), (ushort)(t / 2)), upload, layout with { offset = t * Tile });
        });
        SubmitAfter(device, fence, 3, cmd =>
        {
            for (ushort t = 0; t < 4; t++)
                cmd.ReadbackTextureToBuffer(readback, layout with { offset = t * Tile }, c, TileAt((ushort)(t % 2), (ushort)(t / 2)));
        });

        // C's tile k sits on memory tile k: A's (1, 0), (1, 1), (0, 1), (0, 0)
        int[] expected = [1, 3, 2, 0];
        var read = readback.Map();
        for (var k = 0; k < 4; k++)
            Assert.True(read.Slice((int)((ulong)k * Tile), (int)Tile).SequenceEqual(Pattern(50 + expected[k], (int)Tile)), $"{backend}: memory tile {k} does not hold A's tile {expected[k]}");
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// More than 512 tiles in one call, with no limit on a call's size (oddities: Memory and
    /// resources, sparse binding cost): buffer A's 1024 tiles in one binding, then buffer B's 1024
    /// tiles one binding each onto the same memory in a scattered order, B's run broken in the middle
    /// by a binding of buffer D (D3D12 binds each run in one native call, Vulkan in one bind info).
    /// Bytes copied into A read back through B where B's bindings put them.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void More_than_512_buffer_tiles_in_one_call_land_where_each_binding_says(Backend backend)
    {
        const int n = 1024;
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var a = device.Sparse.CreateSparseBuffer(new BufferDesc { size = n * Tile });
        using var b = device.Sparse.CreateSparseBuffer(new BufferDesc { size = n * Tile });
        using var d = device.Sparse.CreateSparseBuffer(new BufferDesc { size = Tile });
        var type = device.Sparse.GetSparseBufferMemoryDesc(a).type;
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = n * Tile, type = type });
        using var other = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = n * Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = n * Tile });
        using var fence = device.CreateFence();

        // A, B's first half, D, B's second half; B's tile k on memory tile Scatter(k, n)
        var bindings = new NriSparseBufferMemoryBinding[n + 2];
        bindings[0] = new(a, 0, n * Tile, memory);
        for (var k = 0; k < n; k++)
            bindings[k < n / 2 ? 1 + k : 2 + k] = new(b, (ulong)k * Tile, Tile, memory, (ulong)Scatter(k, n) * Tile);
        bindings[1 + n / 2] = new(d, 0, Tile, other);
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), bindings, [], signals: [new NriFenceSubmit(fence, 1)]);

        var mapped = upload.Map();
        for (var t = 0; t < n; t++)
            Stamp(mapped.Slice((int)((ulong)t * Tile), (int)Tile), t);
        upload.Unmap();
        SubmitAfter(device, fence, 1, cmd => cmd.CopyBuffer(a, 0, upload, 0, n * Tile));
        SubmitAfter(device, fence, 2, cmd => cmd.CopyBuffer(readback, 0, b, 0, n * Tile));

        var expected = new byte[(int)Tile];
        var read = readback.Map();
        for (var k = 0; k < n; k++)
        {
            Stamp(expected, Scatter(k, n));
            Assert.True(read.Slice((int)((ulong)k * Tile), (int)Tile).SequenceEqual(expected), $"{backend}: B's tile {k} does not hold A's tile {Scatter(k, n)}");
        }
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// The texture form of the test above: texture A's 32 x 32 tiles in one region, texture C's one
    /// binding each onto the same memory in a scattered order, C's run broken in the middle by a
    /// binding of texture E. Tiles uploaded to A read back from C where C's bindings put them.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void More_than_512_texture_tiles_in_one_call_land_where_each_binding_says(Backend backend)
    {
        const int side = 32, n = side * side;
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var sparse = RequireSparse(device, 1);

        using var a = device.Sparse.CreateSparseTexture(Sparse2D(side * 128, side * 128, 1, 1));
        using var c = device.Sparse.CreateSparseTexture(Sparse2D(side * 128, side * 128, 1, 1));
        using var e = device.Sparse.CreateSparseTexture(Sparse2D(256, 256, 1, 1));
        var type = device.Sparse.GetSparseTextureMemoryDesc(a).type;
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = n * Tile, type = type });
        using var other = device.AllocateMemory(new AllocateMemoryDesc { size = 4 * Tile, type = type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = n * Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = n * Tile });
        using var fence = device.CreateFence();
        static TextureRegionDesc TileAt(int k) => new() { x = (ushort)(k % side * 128), y = (ushort)(k / side * 128), width = 128, height = 128, depth = 1 };

        // A, C's first half, E, C's second half; C's tile k (x, y order) on memory tile Scatter(k, n)
        var bindings = new NriSparseTextureMemoryBinding[n + 2];
        bindings[0] = new(a, new TextureRegionDesc { width = side * 128, height = side * 128, depth = 1 }, memory);
        for (var k = 0; k < n; k++)
            bindings[k < n / 2 ? 1 + k : 2 + k] = new(c, TileAt(k), memory, (ulong)Scatter(k, n) * Tile);
        bindings[1 + n / 2] = new(e, new TextureRegionDesc { width = 256, height = 256, depth = 1 }, other);
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], bindings, signals: [new NriFenceSubmit(fence, 1)]);

        var mapped = upload.Map();
        for (var t = 0; t < n; t++)
            Stamp(mapped.Slice((int)((ulong)t * Tile), (int)Tile), t);
        upload.Unmap();
        var layout = new TextureDataLayoutDesc { rowPitch = 128 * 4, slicePitch = (uint)Tile };
        SubmitAfter(device, fence, 1, cmd =>
        {
            cmd.Barrier([], [], [new NriTextureBarrier(a, Undefined, TextureCopyDestination), new NriTextureBarrier(c, Undefined, TextureCopySource)]);
            for (var t = 0; t < n; t++)
                cmd.UploadBufferToTexture(a, TileAt(t), upload, layout with { offset = (ulong)t * Tile });
        });
        SubmitAfter(device, fence, 2, cmd =>
        {
            for (var k = 0; k < n; k++)
                cmd.ReadbackTextureToBuffer(readback, layout with { offset = (ulong)k * Tile }, c, TileAt(k));
        });

        var expected = new byte[(int)Tile];
        var read = readback.Map();
        for (var k = 0; k < n; k++)
        {
            Stamp(expected, Scatter(k, n));
            Assert.True(read.Slice((int)((ulong)k * Tile), (int)Tile).SequenceEqual(expected), $"{backend}: C's tile {k} does not hold A's tile {Scatter(k, n)}");
        }
        readback.Unmap();
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    private static TextureDesc Sparse2D(ushort width, ushort height, ushort mipNum, ushort layerNum) => new()
    {
        type = TextureType.TEXTURE_2D,
        usage = TextureUsageBits.SHADER_RESOURCE,
        format = Format.RGBA8_UNORM,
        width = width,
        height = height,
        depth = 1,
        mipNum = mipNum,
        layerNum = layerNum,
        sampleNum = 1,
    };

    /// <summary>
    /// Uploads a tightly packed RGBA8 block of <paramref name="width"/> x <paramref name="height"/> x
    /// <paramref name="depth"/> texels into <paramref name="write"/> in one submission and reads the
    /// same-sized <paramref name="read"/> back in the next (after <paramref name="fence"/> reaches
    /// <paramref name="value"/>, which advances by two). Returns the bytes read, tightly packed.
    /// </summary>
    private static byte[] UploadThenRead(NriDevice device, NriFence fence, ref ulong value, NriTexture texture, TextureRegionDesc write, TextureRegionDesc read, byte[] block, int width, int height, int depth)
    {
        var alignment = device.Desc.memoryAlignment;
        var rowBytes = width * 4;
        var layout = new TextureDataLayoutDesc { rowPitch = (uint)Align((ulong)rowBytes, alignment.uploadBufferTextureRow) };
        layout.slicePitch = (uint)Align((ulong)layout.rowPitch * (uint)height, alignment.uploadBufferTextureSlice);
        var size = (ulong)layout.slicePitch * (uint)depth;

        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = size });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = size });
        var mapped = upload.Map();
        for (var z = 0; z < depth; z++)
            for (var y = 0; y < height; y++)
                block.AsSpan((z * height + y) * rowBytes, rowBytes).CopyTo(mapped[(int)(z * layout.slicePitch + y * layout.rowPitch)..]);
        upload.Unmap();

        SubmitAfter(device, fence, value++, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, Undefined, TextureCopyDestination));
            cmd.UploadBufferToTexture(texture, write, upload, layout);
        });
        SubmitAfter(device, fence, value++, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, TextureCopyDestination, TextureCopySource));
            cmd.ReadbackTextureToBuffer(readback, layout, texture, read);
        });

        var result = new byte[block.Length];
        var readBytes = readback.Map();
        for (var z = 0; z < depth; z++)
            for (var y = 0; y < height; y++)
                readBytes.Slice((int)(z * layout.slicePitch + y * layout.rowPitch), rowBytes).CopyTo(result.AsSpan((z * height + y) * rowBytes));
        readback.Unmap();
        return result;
    }

    private static NriSparseExtension RequireSparse(NriDevice device, int tier)
    {
        var reported = device.Desc.tiers.sparseResources;
        Assert.SkipWhen(reported < tier, $"{device.GraphicsApi}: tiers.sparseResources = {reported}, needs {tier}");
        return device.Sparse;
    }

    /// <summary>Submits one command buffer on the graphics queue after <paramref name="fence"/> reaches <paramref name="wait"/>, signals the next value and waits for it.</summary>
    private static void SubmitAfter(NriDevice device, NriFence fence, ulong wait, Action<NriCommandBuffer> record)
    {
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var allocator = queue.CreateCommandAllocator();
        using var commandBuffer = allocator.CreateCommandBuffer();
        commandBuffer.Begin();
        record(commandBuffer);
        commandBuffer.End();
        queue.Submit([commandBuffer], [new NriFenceSubmit(fence, wait)], [new NriFenceSubmit(fence, wait + 1)]);
        Wait(fence, wait + 1);
    }

    private static byte[] Pattern(int seed, int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++) bytes[i] = (byte)(seed * 37 + i * 13 + (i >> 8) * 7);
        return bytes;
    }

    /// <summary>Fills <paramref name="tile"/> with words that differ from every other tile's (<see cref="Pattern"/> repeats after 256 seeds).</summary>
    private static void Stamp(Span<byte> tile, int t)
    {
        var words = MemoryMarshal.Cast<byte, uint>(tile);
        for (var w = 0; w < words.Length; w++) words[w] = (uint)t * 0x9E3779B1u + (uint)w;
    }

    /// <summary>A permutation of [0, <paramref name="n"/>) for <paramref name="n"/> a power of two.</summary>
    private static int Scatter(int k, int n) => (int)(k * 389L % n);
}
