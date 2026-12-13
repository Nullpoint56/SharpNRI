// Tiled resources (NRITiling.h, patch 0059 on next): buffers and textures created without memory,
// whose 64 KiB tiles are bound to memory on a queue by QueueBindTiles, ordered with fences. Every
// result is read back byte for byte; the binding's fence is waited on by the work that uses the
// tiles (Vulkan does not order sparse binding with later submissions by itself).

using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;
using static SharpNRI.Tests.GpuWork;

namespace SharpNRI.Tests;

public sealed class TilingTests
{
    private const ulong Tile = NriApi.TILE_SIZE;

    /// <summary>The interface is there exactly when the device reports a tiled resources tier.</summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void The_interface_is_available_exactly_with_a_tiled_resources_tier(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);

        var tier = device.Desc.tiers.tiledResources;
        var rgba8 = device.GetFormatSupport(Format.RGBA8_UNORM);
        var features = device.Desc.features;
        Record($"{backend}: tiers.tiledResources = {tier}, bindTilesOnCompute {features.bindTilesOnCompute}, bindTilesOnCopy {features.bindTilesOnCopy}, RGBA8_UNORM {rgba8}");
        Assert.Equal(tier != 0, device.TryTiling is not null);
        Assert.Equal(tier != 0, (rgba8 & FormatSupportBits.TILED) != 0);
        Assert.True(tier != 0 || (features.bindTilesOnCompute == 0 && features.bindTilesOnCopy == 0), $"{backend}: queue features without a tier");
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
    /// Tiles bound on a COMPUTE or COPY queue (where <c>features.bindTilesOnCompute</c> /
    /// <c>bindTilesOnCopy</c> says so) are used on the GRAPHICS queue after its fence: a buffer tile
    /// written and read back there holds the bytes.
    /// </summary>
    [Theory]
    [MemberData(nameof(GpuBackendsAndBindingQueues))]
    public void Tiles_bound_on_a_compute_or_copy_queue_serve_the_graphics_queue(Backend backend, QueueType queueType)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages, b => b.QueueFamilies = [new NriQueueFamily(QueueType.GRAPHICS), new NriQueueFamily(QueueType.COMPUTE), new NriQueueFamily(QueueType.COPY)]);
        var tiling = RequireTiling(device, 1);
        var supported = queueType == QueueType.COMPUTE ? device.Desc.features.bindTilesOnCompute : device.Desc.features.bindTilesOnCopy;
        Assert.SkipWhen(supported == 0, $"{backend}: features.bindTilesOn{(queueType == QueueType.COMPUTE ? "Compute" : "Copy")} = 0");
        Assert.SkipWhen(device.Desc.adapterDesc.queueNum[(int)queueType] == 0, $"{backend}: adapterDesc.queueNum[{queueType}] = 0");

        using var buffer = device.CreateBuffer(new BufferDesc { size = Tile, usage = BufferUsageBits.TILED });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = buffer.GetMemoryDesc(MemoryLocation.DEVICE).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        var pattern = Pattern(17, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        using var fence = device.CreateFence();
        tiling.BindTiles(device.GetQueue(queueType), [new NriBufferTileBinding(buffer, 0, Tile, memory)], [], signals: [new NriFenceSubmit(fence, 1)]);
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
        var tiling = RequireTiling(device, 1);

        using var a = device.CreateBuffer(new BufferDesc { size = 4 * Tile, usage = BufferUsageBits.TILED });
        using var b = device.CreateBuffer(new BufferDesc { size = 4 * Tile, usage = BufferUsageBits.TILED });
        Assert.NotEqual(0UL, a.DeviceAddress); // a tiled buffer has an address without memory bound as a whole
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * Tile, type = a.GetMemoryDesc(MemoryLocation.DEVICE).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = Tile });
        var pattern = Pattern(7, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var fence = device.CreateFence();
        tiling.BindTiles(queue, [new NriBufferTileBinding(a, Tile, Tile, memory, Tile), new NriBufferTileBinding(b, 3 * Tile, Tile, memory, Tile)], [], signals: [new NriFenceSubmit(fence, 1)]);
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
        var tiling = RequireTiling(device, 2);

        using var buffer = device.CreateBuffer(new BufferDesc { size = 2 * Tile, usage = BufferUsageBits.TILED });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = Tile, type = buffer.GetMemoryDesc(MemoryLocation.DEVICE).type });
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = Tile });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 2 * Tile });
        var pattern = Pattern(11, (int)Tile);
        pattern.CopyTo(upload.Map());
        upload.Unmap();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var fence = device.CreateFence();
        tiling.BindTiles(queue, [new NriBufferTileBinding(buffer, 0, Tile, memory)], [], signals: [new NriFenceSubmit(fence, 1)]);
        SubmitAfter(device, fence, 1, cmd => cmd.CopyBuffer(buffer, 0, upload, 0, Tile));

        tiling.BindTiles(queue, [new NriBufferTileBinding(buffer, 0, Tile)], [], waits: [new NriFenceSubmit(fence, 2)], signals: [new NriFenceSubmit(fence, 3)]);
        SubmitAfter(device, fence, 3, cmd => cmd.CopyBuffer(readback, 0, buffer, 0, Tile));

        tiling.BindTiles(queue, [new NriBufferTileBinding(buffer, 0, Tile, memory)], [], waits: [new NriFenceSubmit(fence, 4)], signals: [new NriFenceSubmit(fence, 5)]);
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
    public void A_tiled_texture_holds_data_in_bound_tiles_of_its_first_and_last_mip(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var tiling = RequireTiling(device, 1);

        const ushort size = 512, mipNum = 10;
        using var texture = device.CreateTexture(new TextureDesc
        {
            type = TextureType.TEXTURE_2D,
            usage = TextureUsageBits.TILED | TextureUsageBits.SHADER_RESOURCE,
            format = Format.RGBA8_UNORM,
            width = size,
            height = size,
            depth = 1,
            mipNum = mipNum,
            layerNum = 1,
            sampleNum = 1,
        });
        var desc = tiling.GetTextureTiling(texture);
        Record($"{backend}: tile {desc.tileWidth} x {desc.tileHeight} x {desc.tileDepth}, standard mips {desc.standardMipNum}, packed mips {desc.packedMipNum} in {desc.packedTileNum} tile(s)");
        Assert.Equal((128, 128, 1), ((int)desc.tileWidth, (int)desc.tileHeight, (int)desc.tileDepth));
        Assert.Equal(mipNum, desc.standardMipNum + desc.packedMipNum);
        Assert.InRange(desc.standardMipNum, 1, mipNum);
        Assert.True(desc.packedMipNum == 0 ? desc.packedTileNum == 0 : desc.packedTileNum is >= 1 and <= 16, $"{backend}: {desc.packedTileNum} tile(s) for {desc.packedMipNum} packed mip(s)");
        var lastIsPacked = mipNum - 1 >= desc.standardMipNum;
        var lastTiles = lastIsPacked ? desc.packedTileNum : 1u;

        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = (1 + lastTiles) * Tile, type = texture.GetMemoryDesc(MemoryLocation.DEVICE).type });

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
        NriTextureTileBinding[] bindings =
        [
            new(texture, block with { mipOffset = 0 }, memory),
            new(texture, lastIsPacked ? new TextureRegionDesc { mipOffset = desc.standardMipNum } : last, memory, Tile),
        ];
        tiling.BindTiles(queue, [], bindings, signals: [new NriFenceSubmit(fence, 1)]);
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
    /// NRI validation: a tiled texture is never bound to memory as a whole, and a region of a
    /// standard mip starts at a tile.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Validation_refuses_whole_memory_binding_and_a_region_off_the_tile_grid(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var tiling = RequireTiling(device, 1);

        using var texture = device.CreateTexture(new TextureDesc { type = TextureType.TEXTURE_2D, usage = TextureUsageBits.TILED | TextureUsageBits.SHADER_RESOURCE, format = Format.RGBA8_UNORM, width = 512, height = 512, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1 });
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 16 * Tile, type = texture.GetMemoryDesc(MemoryLocation.DEVICE).type });

        var whole = Assert.Throws<NriException>(() => device.BindTextureMemory(texture, memory));
        Assert.Equal(Result.INVALID_ARGUMENT, whole.Result);
        Assert.Contains("is tiled", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();

        var queue = device.GetQueue(QueueType.GRAPHICS);
        var offGrid = Assert.Throws<NriException>(() => tiling.BindTiles(queue, [], [new NriTextureTileBinding(texture, new TextureRegionDesc { x = 64, width = 128, height = 128, depth = 1 }, memory)]));
        Assert.Equal(Result.INVALID_ARGUMENT, offGrid.Result);
        Assert.Contains("must start at a tile", Assert.Single(messages, m => m.IsError).Text, StringComparison.Ordinal);
        messages.Clear();
    }

    private static NriTilingExtension RequireTiling(NriDevice device, int tier)
    {
        var reported = device.Desc.tiers.tiledResources;
        Assert.SkipWhen(reported < tier, $"{device.GraphicsApi}: tiers.tiledResources = {reported}, needs {tier}");
        return device.Tiling;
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
}
