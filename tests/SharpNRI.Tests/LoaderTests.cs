// The Loader extension (NRILoader.h): uncompressed and GDEFLATE data from files and from host memory
// into buffers, textures, sparse tiles and host memory, on every decompression path a request can ask
// for, read back byte for byte. The compressed data is DirectStorage's codec's (LoaderData.cs).

using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;
using static SharpNRI.Tests.GpuWork;

namespace SharpNRI.Tests;

public sealed unsafe class LoaderTests(ITestOutputHelper output)
{
    private const string ChildVariable = "SHARPNRI_TEST_CHILD";
    private const string ChildWithoutDirectStorage = "loader-without-directstorage";
    private const string ChildUnderDotnet = "loader-under-dotnet";
    private const string ChildThreads = "loader-threads";
    private const string ChildBesideOwn = "loader-beside-own-directstorage";

    /// <summary>The state NRI's loader wants its textures in until the batch completes.</summary>
    private static AccessLayoutStage Loading => new() { access = AccessBits.NONE, layout = Layout.GENERAL, stages = StageBits.ALL };

    public static TheoryData<Backend, LoaderSource, LoaderDecompression> Cases
    {
        get
        {
            var data = new TheoryData<Backend, LoaderSource, LoaderDecompression>();
            foreach (var api in NriTestDevice.GpuBackends)
                foreach (var source in new[] { LoaderSource.FILE, LoaderSource.HOST_MEMORY })
                    foreach (var decompression in new[] { LoaderDecompression.AUTO, LoaderDecompression.GPU, LoaderDecompression.CPU })
                        data.Add(new Backend(api), source, decompression);
            return data;
        }
    }

    /// <summary>
    /// One batch with every destination but sparse tiles, compressed and not, from odd offsets of one
    /// source: each holds exactly the bytes its request named, the fence is signaled, and the batch's
    /// result is SUCCESS. The path NRI reports is the CPU when the CPU was asked for.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void A_batch_loads_buffers_textures_and_host_memory(Backend backend, LoaderSource source, LoaderDecompression decompression)
    {
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), Source = source, Decompression = decompression, QueuedRequestMaxNum = 16 });

        var props = extension.GetLoaderProps(loader);
        var path = extension.GetLoaderDecompressionPath(loader, LoaderCompression.GDEFLATE);
        Record($"{backend}: {decompression} -> {path}, staging buffer {props.stagingBufferSize} B");
        Assert.Equal(16u, props.queuedRequestMaxNum);
        Assert.InRange(props.stagingBufferSize, 1u << 20, 1u << 31);
        Assert.Equal(LoaderDecompressionPath.NONE, extension.GetLoaderDecompressionPath(loader, LoaderCompression.NONE));
        Assert.NotEqual(LoaderDecompressionPath.NONE, path);
        if (decompression == LoaderDecompression.CPU) Assert.Equal(LoaderDecompressionPath.CPU, path);

        // One region of one mip, in the data's layout: rows at multiples of 256 bytes
        const int regionX = 8, regionY = 4, regionWidth = 70, regionHeight = 20, regionRow = 512;
        var region = LoaderData.Buffer.AsSpan(1000, regionRow * (regionHeight - 1) + regionWidth * 4).ToArray();

        using var data = new Source(source, extension);
        var plain = data.Add(LoaderData.Buffer, oddOffset: true);
        var regionData = data.Add(region, oddOffset: true);
        var buffer = data.Add(LoaderData.Compressed("buffer"), oddOffset: true);
        var mips = data.Add(LoaderData.Compressed("mips"), oddOffset: true);
        data.Complete();

        const int plainOffset = 24, plainSize = 100_001, compressedOffset = 131_072 + 64;
        using var destination = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = (ulong)(compressedOffset + LoaderData.Buffer.Length), usage = BufferUsageBits.SHADER_RESOURCE });
        using var texture = device.CreateCommittedTexture(MemoryLocation.DEVICE, LoaderData.Texture);
        Run(device, cmd => cmd.Barrier(new NriTextureBarrier(texture, Undefined, Loading)));

        using var hostPlain = new HostMemory(plainSize);
        using var hostCompressed = new HostMemory(LoaderData.Buffer.Length);
        using var fence = device.CreateFence();
        NriLoaderRequest[] requests =
        [
            data.Request(plain, NriLoaderDestination.Buffer(destination, plainOffset, plainSize), size: plainSize),
            data.Request(buffer, NriLoaderDestination.Buffer(destination, compressedOffset, (uint)LoaderData.Buffer.Length), LoaderData.Buffer.Length),
            data.Request(plain, NriLoaderDestination.HostMemory(hostPlain.Address, plainSize), size: plainSize),
            data.Request(buffer, NriLoaderDestination.HostMemory(hostCompressed.Address, (uint)LoaderData.Buffer.Length), LoaderData.Buffer.Length),
            data.Request(mips, NriLoaderDestination.TextureMips(texture), LoaderData.Mips.Length),
            data.Request(regionData, NriLoaderDestination.TextureRegion(texture, new TextureRegionDesc { x = regionX, y = regionY, width = regionWidth, height = regionHeight, depth = 1, layerOffset = 1 })),
        ];
        Assert.True(extension.TrySubmitLoaderBatch(loader, requests, out var batch, signalFences: [new NriFenceSubmit(fence, 1)]));
        Assert.NotEqual(0UL, batch);
        Assert.Equal(Result.SUCCESS, Complete(loader, batch));
        Wait(fence, 1);

        Assert.True(hostPlain.Bytes.SequenceEqual(LoaderData.Buffer.AsSpan(0, plainSize)), "uncompressed, host memory");
        Assert.True(hostCompressed.Bytes.SequenceEqual(LoaderData.Buffer), "compressed, host memory");

        // Back from the GPU
        var layout = LoaderData.MipLayout(LoaderData.Texture, 0, LoaderData.Texture.mipNum);
        using var bufferReadback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = destination.Desc.size });
        using var mipReadback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = (ulong)layout[^1].End + 512 });
        using var regionReadback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = regionRow * regionHeight });
        Run(device, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, Loading, TextureCopySource));
            cmd.CopyBuffer(bufferReadback, 0, destination, 0, destination.Desc.size);
            foreach (var mip in layout)
                cmd.ReadbackTextureToBuffer(mipReadback, new TextureDataLayoutDesc { offset = (ulong)mip.Offset, rowPitch = (uint)mip.RowPitch, slicePitch = (uint)(mip.RowPitch * mip.Height) },
                    texture, new TextureRegionDesc { width = (ushort)mip.Width, height = (ushort)mip.Height, depth = 1, mipOffset = (ushort)mip.Index });
            cmd.ReadbackTextureToBuffer(regionReadback, new TextureDataLayoutDesc { rowPitch = regionRow, slicePitch = regionRow * regionHeight },
                texture, new TextureRegionDesc { x = regionX, y = regionY, width = regionWidth, height = regionHeight, depth = 1, layerOffset = 1 });
        });

        var bytes = bufferReadback.Map();
        Assert.True(bytes.Slice(plainOffset, plainSize).SequenceEqual(LoaderData.Buffer.AsSpan(0, plainSize)), "uncompressed, buffer");
        Assert.True(bytes.Slice(compressedOffset, LoaderData.Buffer.Length).SequenceEqual(LoaderData.Buffer), "compressed, buffer");
        bufferReadback.Unmap();

        bytes = mipReadback.Map();
        foreach (var mip in layout) AssertRows(LoaderData.Mips.AsSpan(mip.Offset), bytes[mip.Offset..], mip.RowPitch, mip.Width * 4, mip.Height, $"mip {mip.Index}");
        mipReadback.Unmap();

        bytes = regionReadback.Map();
        AssertRows(region, bytes, regionRow, regionWidth * 4, regionHeight, "region");
        regionReadback.Unmap();
        AssertNoErrors(messages);
    }

    /// <summary>
    /// One request as large as the staging buffer, 1024 tiles of 64 KiB: every tile is decompressed. A
    /// thread group of NRI's shader takes one tile after the other, so one limit of steps for all of its
    /// tiles left some undone and reported success (lavapipe with 4 threads; more threads share them out).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_request_of_many_tiles_is_decompressed_completely(Backend backend)
    {
        const int tileNum = 1024, tileSize = 65_536, sourceTiles = 4; // the full tiles of LoaderData.Buffer
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), Source = LoaderSource.HOST_MEMORY, StagingBufferSize = tileNum * tileSize });
        Assert.True(extension.GetLoaderProps(loader).stagingBufferSize >= tileNum * tileSize);
        Record($"{backend}: {extension.GetLoaderDecompressionPath(loader, LoaderCompression.GDEFLATE)}");

        using var data = new Source(LoaderSource.HOST_MEMORY, extension);
        var block = data.Add(LoaderData.RepeatTiles(LoaderData.Compressed("buffer"), tileNum));
        data.Complete();
        using var destination = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = tileNum * tileSize, usage = BufferUsageBits.SHADER_RESOURCE });
        Assert.True(extension.TrySubmitLoaderBatch(loader, [data.Request(block, NriLoaderDestination.Buffer(destination, 0, tileNum * tileSize), tileNum * tileSize)], out var batch));
        Assert.Equal(Result.SUCCESS, Complete(loader, batch));

        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = tileNum * tileSize });
        Run(device, cmd => cmd.CopyBuffer(readback, 0, destination, 0, tileNum * tileSize));
        var bytes = readback.Map();
        var wrong = new List<int>();
        for (var i = 0; i < tileNum; i++)
            if (!bytes.Slice(i * tileSize, tileSize).SequenceEqual(LoaderData.Buffer.AsSpan(i % sourceTiles * tileSize, tileSize)))
                wrong.Add(i);
        readback.Unmap();
        Assert.True(wrong.Count == 0, $"{wrong.Count} tiles are wrong: {string.Join(", ", wrong.Take(16))}");
        AssertNoErrors(messages);
    }

    /// <summary>
    /// A loader goes away at once while another one has decompression left for its UpdateLoader. On D3D12
    /// NRI waits for DirectStorage when a loader is destroyed; the staging buffer, one for the process, is
    /// full of the other one's requests, so waiting for those would never end on one thread.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_loader_is_destroyed_beside_a_busy_one(Backend backend)
    {
        const int requestNum = 32, tileSize = 65_536;
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var busy = extension.CreateLoader(new NriLoaderDesc { Queue = queue, Source = LoaderSource.HOST_MEMORY, Decompression = LoaderDecompression.CPU, StagingBufferSize = tileSize });
        using var other = extension.CreateLoader(new NriLoaderDesc { Queue = queue, Source = LoaderSource.HOST_MEMORY, StagingBufferSize = tileSize });

        using var data = new Source(LoaderSource.HOST_MEMORY, extension);
        var block = data.Add(LoaderData.RepeatTiles(LoaderData.Compressed("buffer"), 1));
        data.Complete();
        using var destination = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = requestNum * tileSize, usage = BufferUsageBits.SHADER_RESOURCE });
        var requests = Enumerable.Range(0, requestNum).Select(i => data.Request(block, NriLoaderDestination.Buffer(destination, (ulong)i * tileSize, tileSize), tileSize)).ToArray();
        Assert.True(extension.TrySubmitLoaderBatch(busy, requests, out var batch));
        Thread.Sleep(200); // DirectStorage's threads fill the staging buffer

        var destruction = new Thread(other.Dispose);
        destruction.Start();
        var atOnce = destruction.Join(TimeSpan.FromSeconds(5));
        Assert.Equal(Result.SUCCESS, Complete(busy, batch)); // lets a waiting destruction go on, so that a failure is not a hang
        destruction.Join();
        Assert.True(atOnce, "destroying a loader waited for the requests of another one");
        AssertNoErrors(messages);
    }

    /// <summary>
    /// Two compressed tiles of a sparse texture, loaded in a batch whose wait fence is the one their
    /// binding signals, hold the tile data; the tiles' shape is the device's.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Sparse_tiles_load_once_their_binding_signals(Backend backend)
    {
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        Assert.SkipWhen(device.Desc.tiers.sparseResources == 0, $"{backend}: tiers.sparseResources = 0");
        var sparse = device.Sparse;
        var extension = device.Loader;

        const ushort size = 512;
        using var texture = sparse.CreateSparseTexture(new TextureDesc { type = TextureType.TEXTURE_2D, usage = TextureUsageBits.SHADER_RESOURCE, format = Format.RGBA8_UNORM, width = size, height = size, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1 });
        var shape = sparse.GetTextureSparseDesc(texture);
        Assert.True(2 * shape.tileWidth <= size && shape.tileHeight <= size, $"tile {shape.tileWidth}x{shape.tileHeight}");

        const ulong tile = NriApi.SPARSE_TILE_SIZE;
        using var memory = device.AllocateMemory(new AllocateMemoryDesc { size = 2 * tile, type = sparse.GetSparseTextureMemoryDesc(texture).type });
        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), Source = LoaderSource.HOST_MEMORY });
        Record($"{backend}: tile {shape.tileWidth}x{shape.tileHeight}, {extension.GetLoaderDecompressionPath(loader, LoaderCompression.GDEFLATE)}");
        Run(device, cmd => cmd.Barrier(new NriTextureBarrier(texture, Undefined, Loading)));

        using var data = new Source(LoaderSource.HOST_MEMORY, extension);
        var tiles = data.Add(LoaderData.Compressed("tiles"));
        data.Complete();

        var region = new TextureRegionDesc { x = shape.tileWidth, width = shape.tileWidth, height = shape.tileHeight, depth = 1 };
        var both = new TextureRegionDesc { width = (ushort)(2 * shape.tileWidth), height = shape.tileHeight, depth = 1 };
        using var fence = device.CreateFence();
        sparse.BindSparseMemory(device.GetQueue(QueueType.GRAPHICS), [], [new NriSparseTextureMemoryBinding(texture, both, memory)], signals: [new NriFenceSubmit(fence, 1)]);
        Assert.True(extension.TrySubmitLoaderBatch(loader, [data.Request(tiles, NriLoaderDestination.SparseTextureTiles(texture, both), LoaderData.Tiles.Length)],
            out var batch, new NriFenceSubmit(fence, 1), [new NriFenceSubmit(fence, 2)]));
        Assert.Equal(Result.SUCCESS, Complete(loader, batch));

        var rowPitch = shape.tileWidth * 4;
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 2 * tile });
        Run(device, cmd =>
        {
            cmd.Barrier(new NriTextureBarrier(texture, Loading, TextureCopySource));
            for (var i = 0; i < 2; i++)
                cmd.ReadbackTextureToBuffer(readback, new TextureDataLayoutDesc { offset = (ulong)i * tile, rowPitch = (uint)rowPitch, slicePitch = (uint)tile },
                    texture, region with { x = (ushort)(i * shape.tileWidth) });
        });
        Assert.True(readback.Map().SequenceEqual(LoaderData.Tiles), $"{backend}: the tiles do not hold the loaded data");
        readback.Unmap();
        AssertNoErrors(messages);
    }

    /// <summary>
    /// With a wait fence not reached yet a batch stays pending: the loader refuses disposal, takes no
    /// request past its limit (<c>false</c>, no batch), and overwrites nothing. A canceled request is not
    /// a failure, and the batch completes once the fence is there.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_batch_waits_for_its_fence_and_the_loader_for_its_batches(Backend backend)
    {
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        var queue = device.GetQueue(QueueType.GRAPHICS);
        var loader = extension.CreateLoader(new NriLoaderDesc { Queue = queue, Source = LoaderSource.HOST_MEMORY, QueuedRequestMaxNum = 2 });
        using var data = new Source(LoaderSource.HOST_MEMORY, extension);
        var plain = data.Add(LoaderData.Buffer);
        data.Complete();

        const uint size = 4096;
        using var kept = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = size });
        using var canceled = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = size });
        using var gate = device.CreateFence();
        using var done = device.CreateFence();
        NriLoaderRequest[] requests =
        [
            data.Request(plain, NriLoaderDestination.Buffer(kept, 0, size), size: (int)size),
            data.Request(plain, NriLoaderDestination.Buffer(canceled, 0, size), size: (int)size, tag: 0x12),
        ];
        Assert.True(extension.TrySubmitLoaderBatch(loader, requests, out var batch, new NriFenceSubmit(gate, 1), [new NriFenceSubmit(done, 1)]));

        for (var i = 0; i < 20; i++)
        {
            extension.UpdateLoader(loader);
            Thread.Sleep(1);
        }
        Assert.Equal(Result.NOT_READY, extension.GetLoaderBatchResult(loader, batch));
        Assert.Equal(0UL, done.Value);
        var busy = Assert.Throws<InvalidOperationException>(loader.Dispose);
        Assert.Contains("UpdateLoader", busy.Message, StringComparison.Ordinal);
        Assert.False(loader.IsDisposed);
        Assert.False(extension.TrySubmitLoaderBatch(loader, requests.AsSpan(0, 1), out var refused));
        Assert.Equal(0UL, refused);
        Assert.Throws<ArgumentException>(() => extension.TrySubmitLoaderBatch(loader, [requests[0], requests[0], requests[0]], out _));
        extension.CancelLoaderRequests(loader, mask: 0xF0, value: 0x10);

        queue.Submit([], signals: [new NriFenceSubmit(gate, 1)]);
        Assert.Equal(Result.SUCCESS, Complete(loader, batch));
        Wait(done, 1);
        loader.Dispose();

        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = size });
        Run(device, cmd => cmd.CopyBuffer(readback, 0, kept, 0, size));
        Assert.True(readback.Map().SequenceEqual(LoaderData.Buffer.AsSpan(0, (int)size)), "the request that was not canceled");
        readback.Unmap();
        AssertNoErrors(messages);
    }

    /// <summary>
    /// A full loader, 4032 requests in one batch, one after the other in a file and of sizes no read is
    /// aligned to: off D3D12 neighbours share a read, and each gets its own bytes and nothing else. One
    /// request more in flight is refused at creation.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Neighbours_in_a_file_load_their_own_bytes(Backend backend)
    {
        const int Most = 4032, Longest = 2999;
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = queue, QueuedRequestMaxNum = Most });
        Assert.Equal((uint)Most, extension.GetLoaderProps(loader).queuedRequestMaxNum);

        using var data = new Source(LoaderSource.FILE, extension);
        var random = new Random(1);
        var blocks = new (long Offset, int Size)[Most];
        var bytes = new byte[Most][];
        for (var i = 0; i < Most; i++)
        {
            bytes[i] = new byte[random.Next(1, Longest + 1)];
            random.NextBytes(bytes[i]);
            blocks[i] = data.Add(bytes[i]);
        }
        data.Complete();

        using var host = new HostMemory(Most * (Longest + 1));
        var requests = new NriLoaderRequest[Most];
        for (var i = 0; i < Most; i++) requests[i] = data.Request(blocks[i], NriLoaderDestination.HostMemory(host.Address + i * (Longest + 1), (uint)blocks[i].Size));
        Assert.True(extension.TrySubmitLoaderBatch(loader, requests, out var batch));
        Assert.Equal(Result.SUCCESS, Complete(loader, batch));
        for (var i = 0; i < Most; i++)
        {
            var slot = host.Bytes.Slice(i * (Longest + 1), Longest + 1);
            Assert.True(slot[..blocks[i].Size].SequenceEqual(bytes[i]), $"request {i}");
            Assert.True(slot[blocks[i].Size..].IndexOfAnyExcept((byte)0) < 0, $"beyond request {i}");
        }
        AssertNoErrors(messages);

        var refused = Assert.Throws<NriException>(() => extension.CreateLoader(new NriLoaderDesc { Queue = queue, QueuedRequestMaxNum = Most + 1 }));
        Assert.Equal(Result.INVALID_ARGUMENT, refused.Result);
    }

    /// <summary>
    /// Data that is no GDEFLATE stream fails its request and no other: the batch answers EXT_ERROR, the
    /// reason reaches the message handler, the fence is signaled, and the request beside it is intact.
    /// Submitted again, each in a batch of its own, they tell which one failed.
    /// (The stream's header is what NRI itself checks; the rest of the data is the application's to check.)
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Data_that_is_no_stream_fails_its_own_request_only(Backend backend)
    {
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), Source = LoaderSource.HOST_MEMORY, Decompression = LoaderDecompression.CPU });

        var broken = LoaderData.Compressed("buffer");
        broken[0] ^= 0xFF; // the codec's id
        using var data = new Source(LoaderSource.HOST_MEMORY, extension);
        var bad = data.Add(broken);
        var good = data.Add(LoaderData.Compressed("tiles"));
        data.Complete();

        using var destination = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = (ulong)LoaderData.Buffer.Length });
        using var host = new HostMemory(LoaderData.Tiles.Length);
        using var fence = device.CreateFence();
        NriLoaderRequest[] requests =
        [
            data.Request(bad, NriLoaderDestination.Buffer(destination, 0, (uint)LoaderData.Buffer.Length), LoaderData.Buffer.Length),
            data.Request(good, NriLoaderDestination.HostMemory(host.Address, (uint)LoaderData.Tiles.Length), LoaderData.Tiles.Length),
        ];
        Assert.True(extension.TrySubmitLoaderBatch(loader, requests, out var batch, signalFences: [new NriFenceSubmit(fence, 1)]));
        Assert.Equal(Result.EXT_ERROR, Complete(loader, batch));
        Wait(fence, 1);

        Assert.True(host.Bytes.SequenceEqual(LoaderData.Tiles), "the intact request");
        var error = Assert.Single(Snapshot(messages), m => m.IsError);
        output.WriteLine(error.Text);
        Assert.Contains("request failed", error.Text, StringComparison.Ordinal);

        var alone = new Result[requests.Length];
        for (var i = 0; i < requests.Length; i++)
        {
            Assert.True(extension.TrySubmitLoaderBatch(loader, requests.AsSpan(i, 1), out var one));
            alone[i] = Complete(loader, one);
        }
        Assert.Equal([Result.EXT_ERROR, Result.SUCCESS], alone);
    }

    /// <summary>
    /// What cannot be loaded is refused at the call, with a reason: a missing file by the OS's code, and
    /// under NRI's validation a read past the end of the file and a destination of another size.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void What_cannot_be_loaded_is_refused_with_the_reason(Backend backend)
    {
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;

        var missing = Path.Combine(Path.GetTempPath(), $"sharpnri-ŋ-{Guid.NewGuid():N}.bin");
        var notFound = Assert.Throws<NriExternalException>(() => extension.OpenLoaderFile(missing));
        Assert.Contains(missing, notFound.Message, StringComparison.Ordinal);

        using var loader = extension.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS) });
        using var data = new Source(LoaderSource.FILE, extension);
        var all = data.Add(LoaderData.Tiles);
        data.Complete();
        using var host = new HostMemory(LoaderData.Tiles.Length + 1);

        var beyond = data.Request(all, NriLoaderDestination.HostMemory(host.Address, (uint)LoaderData.Tiles.Length + 1), size: LoaderData.Tiles.Length + 1);
        var pastTheEnd = Assert.Throws<NriException>(() => extension.TrySubmitLoaderBatch(loader, [beyond], out _));
        Assert.Equal(Result.INVALID_ARGUMENT, pastTheEnd.Result);
        Assert.Contains("beyond the end of the file", pastTheEnd.Message, StringComparison.Ordinal);

        var otherSize = data.Request(all, NriLoaderDestination.HostMemory(host.Address, 16));
        Assert.Contains("must be equal to the size of the data", Assert.Throws<NriException>(() => extension.TrySubmitLoaderBatch(loader, [otherSize], out _)).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// D3D12 without DirectStorage's DLLs: the device is created, says so once in a warning, and has no
    /// Loader extension; everything else works. In a child process that finds no DLL beside the application.
    /// </summary>
    [Fact]
    public void D3D12_without_DirectStorage_has_no_loader_and_says_why()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        var self = Environment.ProcessPath!;
        var dotnet = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var lines = RunChild(ChildWithoutDirectStorage, self, dotnet ? Assembly.GetEntryAssembly()!.Location : null);
        Assert.Contains("RESULT loader: absent", lines, StringComparison.Ordinal);
    }

    /// <summary>
    /// The DLLs beside the application are found when the executable is somewhere else: "dotnet
    /// SharpNRI.Tests.dll", where Windows looks for them beside dotnet.exe.
    /// </summary>
    [Fact]
    public void D3D12_finds_DirectStorage_beside_the_application_under_the_dotnet_host()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "dstorage.dll")), "no dstorage.dll beside the tests; tools/build-native.ps1 stages it");
        var dotnet = Path.Combine(Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..")), "dotnet.exe");
        Assert.SkipUnless(File.Exists(dotnet), $"{dotnet} is absent");
        var lines = RunChild(ChildUnderDotnet, dotnet, Assembly.GetExecutingAssembly().Location);
        Assert.Contains("RESULT loader: present", lines, StringComparison.Ordinal);
    }

    /// <summary>
    /// DirectStorage's threads, one of them at the highest priority, run in applications that load with it
    /// and in no other: a D3D12 device starts none, the first loader does. In a child process, because
    /// they live as long as any device that had a loader.
    /// </summary>
    [Fact]
    public void D3D12_starts_the_threads_of_DirectStorage_with_the_first_loader()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "dstorage.dll")), "no dstorage.dll beside the tests; tools/build-native.ps1 stages it");
        var self = Environment.ProcessPath!;
        var dotnet = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var lines = RunChild(ChildThreads, self, dotnet ? Assembly.GetEntryAssembly()!.Location : null);
        Assert.Contains("RESULT with a device: 0", lines, StringComparison.Ordinal);
        Assert.DoesNotContain("RESULT with a loader: 0", lines, StringComparison.Ordinal);
    }

    /// <summary>
    /// An application with a DirectStorage queue of its own, which keeps the staging buffer's size from
    /// being changed: a loader made after it still knows the size (32 MB, DirectStorage's default), whether
    /// NRI has loaded before in the process, with another size, or not. It cannot be queried, and a loader
    /// that has it wrong refuses every request or takes ones that never fit.
    /// </summary>
    [Fact]
    public void D3D12_loads_beside_an_application_that_uses_DirectStorage_too()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        Assert.SkipUnless(File.Exists(Path.Combine(AppContext.BaseDirectory, "dstorage.dll")), "no dstorage.dll beside the tests; tools/build-native.ps1 stages it");
        var self = Environment.ProcessPath!;
        var dotnet = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var lines = RunChild(ChildBesideOwn, self, dotnet ? Assembly.GetEntryAssembly()!.Location : null);
        Assert.Contains("RESULT first loader: 32 MB, SUCCESS, same bytes: True", lines, StringComparison.Ordinal);
        Assert.Contains("RESULT after 64 MB: 32 MB, SUCCESS, same bytes: True", lines, StringComparison.Ordinal);
    }

    private string RunChild(string name, string executable, string? argument)
    {
        var start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, UseShellExecute = false };
        if (argument is not null) start.ArgumentList.Add(argument);
        start.Environment[ChildVariable] = name;
        using var child = Process.Start(start)!;
        var text = child.StandardOutput.ReadToEnd();
        Assert.True(child.WaitForExit(GpuTimeout), $"the {name} child did not finish");
        output.WriteLine(text);
        Assert.Equal(0, child.ExitCode);
        return text;
    }

    [ModuleInitializer]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2255", Justification = "the child mode must run before xunit's entry point")]
    internal static void RunChildIfAsked()
    {
        var name = Environment.GetEnvironmentVariable(ChildVariable);
        if (name is not (ChildWithoutDirectStorage or ChildUnderDotnet or ChildThreads or ChildBesideOwn)) return;
        int code;
        try
        {
            code = name switch { ChildUnderDotnet => UnderDotnet(), ChildThreads => Threads(), ChildBesideOwn => BesideOwnDirectStorage(), _ => WithoutDirectStorage() };
        }
        catch (Exception e)
        {
            Console.WriteLine("FAIL " + e.ToString().ReplaceLineEndings(" / "));
            code = 1;
        }
        Console.Out.Flush();
        Environment.Exit(code);
    }

    private static int UnderDotnet()
    {
        using var device = NriDevice.Create(new NriDeviceOptions { GraphicsApi = GraphicsAPI.D3D12, Adapter = NriTestDevice.AdapterFor(GraphicsAPI.D3D12), EnableNriValidation = true });
        Console.WriteLine($"RESULT process: {Path.GetFileName(Environment.ProcessPath)}");
        Console.WriteLine($"RESULT loader: {(device.TryLoader is null ? "absent" : "present")}");
        using var loader = device.TryLoader?.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS) }); // needs dstoragecore.dll too
        return loader is null ? 1 : 0;
    }

    private static int Threads()
    {
        using var device = NriDevice.Create(new NriDeviceOptions { GraphicsApi = GraphicsAPI.D3D12, Adapter = NriTestDevice.AdapterFor(GraphicsAPI.D3D12), EnableNriValidation = true });
        Console.WriteLine($"RESULT with a device: {DirectStorageThreads()}");
        using var loader = device.Loader.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS) });
        Console.WriteLine($"RESULT with a loader: {DirectStorageThreads()}");
        return 0;
    }

    private static int BesideOwnDirectStorage()
    {
        static NriDevice Device() => NriDevice.Create(new NriDeviceOptions
        {
            GraphicsApi = GraphicsAPI.D3D12, Adapter = NriTestDevice.AdapterFor(GraphicsAPI.D3D12), EnableNriValidation = true,
            MessageHandler = (in NriMessage m) => { if (m.IsError) Console.WriteLine($"  {m}"); },
        });
        static void Load(NriDevice device, string what)
        {
            using var loader = device.Loader.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), Source = LoaderSource.HOST_MEMORY });
            using var data = new Source(LoaderSource.HOST_MEMORY, device.Loader);
            var block = data.Add(LoaderData.Tiles);
            data.Complete();
            using var host = new HostMemory(LoaderData.Tiles.Length);
            var size = device.Loader.GetLoaderProps(loader).stagingBufferSize >> 20;
            try
            {
                if (!device.Loader.TrySubmitLoaderBatch(loader, [data.Request(block, NriLoaderDestination.HostMemory(host.Address, (uint)block.Size))], out var batch)) throw new InvalidOperationException("full");
                Console.WriteLine($"RESULT {what}: {size} MB, {Complete(loader, batch)}, same bytes: {host.Bytes.SequenceEqual(LoaderData.Tiles)}");
            }
            catch (NriException e)
            {
                Console.WriteLine($"RESULT {what}: {size} MB, {e.Message}");
            }
        }

        using (var device = Device())
        using (new OwnDirectStorage())
            Load(device, "first loader");
        using (var device = Device())
        using (var loader = device.Loader.CreateLoader(new NriLoaderDesc { Queue = device.GetQueue(QueueType.GRAPHICS), StagingBufferSize = 64 << 20 }))
            Console.WriteLine($"RESULT asked for 64 MB: {device.Loader.GetLoaderProps(loader).stagingBufferSize >> 20} MB");
        using (var own = new OwnDirectStorage())
        {
            var device = Device();
            Load(device, "after 64 MB");
            own.Dispose(); // the factory holds the device: it goes first
            device.Dispose();
        }
        return 0;
    }

    /// <summary>What an application's own use of DirectStorage keeps alive: the process's factory and a queue.</summary>
    private sealed class OwnDirectStorage : IDisposable
    {
        private nint _factory, _queue;

        [StructLayout(LayoutKind.Sequential)]
        private struct QueueDesc { public ulong SourceType; public ushort Capacity; public sbyte Priority; public nint Name, Device; }

        public OwnDirectStorage()
        {
            Marshal.ThrowExceptionForHR(DStorageGetFactory(new Guid("6924ea0c-c3cd-4826-b10a-f64f4ed927c1"), out _factory));
            var desc = new QueueDesc { Capacity = 128 }; // files, normal priority, no device
            var id = new Guid("cfdbd83f-9e06-4fda-8ea5-69042137f49b"); // IDStorageQueue
            nint queue;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, QueueDesc*, Guid*, nint*, int>)(*(void***)_factory)[3])(_factory, &desc, &id, &queue)); // CreateQueue
            _queue = queue;
        }

        public void Dispose()
        {
            if (_queue != 0) Marshal.Release(_queue);
            if (_factory != 0) Marshal.Release(_factory);
            _queue = _factory = 0;
        }

        [DllImport("dstorage", ExactSpelling = true)]
        private static extern int DStorageGetFactory(in Guid id, out nint factory);
    }

    /// <summary>The threads of this process that DirectStorage has named after itself.</summary>
    private static int DirectStorageThreads()
    {
        const uint THREAD_QUERY_LIMITED_INFORMATION = 0x800;
        Thread.Sleep(200); // a thread names itself after it has started
        using var process = Process.GetCurrentProcess();
        var num = 0;
        foreach (ProcessThread thread in process.Threads)
        {
            var handle = OpenThread(THREAD_QUERY_LIMITED_INFORMATION, false, (uint)thread.Id);
            if (handle == 0) continue; // it has ended
            if (GetThreadDescription(handle, out var text) >= 0)
            {
                var name = Marshal.PtrToStringUni(text) ?? "";
                Marshal.FreeHGlobal(text); // LocalFree
                if (name.StartsWith("DirectStorage", StringComparison.Ordinal))
                {
                    Console.WriteLine($"  {name}");
                    num++;
                }
            }
            CloseHandle(handle);
        }
        return num;
    }

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern nint OpenThread(uint access, bool inherit, uint id);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern int GetThreadDescription(nint thread, out nint description);

    [DllImport("kernel32", ExactSpelling = true)]
    private static extern bool CloseHandle(nint handle);

    private static int WithoutDirectStorage()
    {
        // As if the application shipped no DLL: the binding looks in another directory, and LoadLibrary by
        // name in System32 only
        const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800;
        var adapter = NriTestDevice.AdapterFor(GraphicsAPI.D3D12); // loads NRI.dll and selects the Agility SDK
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", Path.GetTempPath());
        if (!SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32)) throw new System.ComponentModel.Win32Exception();

        var messages = new List<NriMessage>();
        using var device = NriDevice.Create(new NriDeviceOptions
        {
            GraphicsApi = GraphicsAPI.D3D12, Adapter = adapter, EnableNriValidation = true,
            MessageHandler = (in NriMessage m) => { lock (messages) messages.Add(m); },
        });
        foreach (var m in messages.Where(m => m.Text.Contains("dstorage", StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"RESULT {m}");
        if (device.Desc.features.loader != 0 || device.TryLoader is not null)
        {
            Console.WriteLine("FAIL the loader is there");
            return 1;
        }
        if (!messages.Any(m => m.Type == Message.WARNING && m.Text.Contains("dstorage.dll", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("FAIL no warning names dstorage.dll");
            return 1;
        }
        try
        {
            _ = device.Loader;
            Console.WriteLine("FAIL NriDevice.Loader did not throw");
            return 1;
        }
        catch (NriUnsupportedException) { }
        Console.WriteLine("RESULT loader: absent");
        return messages.Any(m => m.IsError) ? 1 : 0;
    }

    [DllImport("kernel32", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetDefaultDllDirectories(uint directoryFlags);

    // ---------------------------------------------------------------- helpers

    private static NriDevice CreateDevice(Backend backend, List<NriMessage> messages)
    {
        TestDevice.RequireAvailable(backend);
        var device = TestDevice.Create(backend.Api, messages);
        if (device.Desc.features.loader != 0) return device;
        device.Dispose();
        Assert.Skip($"{backend}: features.loader = 0" + (backend.Api == GraphicsAPI.D3D12 ? " (no dstorage.dll and dstoragecore.dll beside the tests; tools/build-native.ps1 stages them)" : ""));
        return null!;
    }

    /// <summary>
    /// With EnableManualDecompression, UpdateLoader decompresses nothing: a batch that needs the CPU stays
    /// pending until other threads take its requests, beside the updates, and then holds the right bytes.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Manual_decompression_runs_only_on_the_threads_that_ask_for_it(Backend backend)
    {
        const int copies = 24;
        var messages = new List<NriMessage>();
        using var device = CreateDevice(backend, messages);
        var extension = device.Loader;
        using var loader = extension.CreateLoader(new NriLoaderDesc
        {
            Queue = device.GetQueue(QueueType.GRAPHICS), Decompression = LoaderDecompression.CPU, QueuedRequestMaxNum = 2 * copies, EnableManualDecompression = true,
        });
        var size = LoaderData.Buffer.Length;
        var stride = (size + 255) & ~255;
        using var data = new Source(LoaderSource.FILE, extension);
        var block = data.Add(LoaderData.Compressed("buffer"), oddOffset: true);
        data.Complete();
        using var buffer = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = (ulong)(stride * copies), usage = BufferUsageBits.SHADER_RESOURCE });
        using var host = new HostMemory(stride * copies);
        var requests = new List<NriLoaderRequest>();
        for (var i = 0; i < copies; i++)
        {
            requests.Add(data.Request(block, NriLoaderDestination.Buffer(buffer, (ulong)(i * stride), (uint)size), size));
            requests.Add(data.Request(block, NriLoaderDestination.HostMemory(host.Address + i * stride, (uint)size), size));
        }
        Assert.True(extension.TrySubmitLoaderBatch(loader, CollectionsMarshal.AsSpan(requests), out var batch));

        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 200; Thread.Sleep(1)) extension.UpdateLoader(loader);
        Assert.Equal(Result.NOT_READY, extension.GetLoaderBatchResult(loader, batch));

        var stop = false;
        var decompressed = 0;
        var threads = Enumerable.Range(0, 3).Select(_ => new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
                if (extension.DecompressLoaderRequest(loader)) Interlocked.Increment(ref decompressed);
                else Thread.Yield();
        })).ToArray();
        foreach (var thread in threads) thread.Start();
        Result result;
        try
        {
            result = Complete(loader, batch);
        }
        finally
        {
            Volatile.Write(ref stop, true);
            foreach (var thread in threads) thread.Join();
        }
        Assert.Equal(Result.SUCCESS, result);
        Assert.Equal(2 * copies, decompressed);

        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = buffer.Desc.size });
        Run(device, cmd => cmd.CopyBuffer(readback, 0, buffer, 0, buffer.Desc.size));
        var bytes = readback.Map();
        for (var i = 0; i < copies; i++)
        {
            Assert.True(bytes.Slice(i * stride, size).SequenceEqual(LoaderData.Buffer), $"buffer, copy {i}");
            Assert.True(host.Bytes.Slice(i * stride, size).SequenceEqual(LoaderData.Buffer), $"host memory, copy {i}");
        }
        readback.Unmap();
        AssertNoErrors(messages);
    }

    /// <summary>Updates the loader until the batch is complete.</summary>
    private static Result Complete(NriLoader loader, ulong batch)
    {
        var clock = Stopwatch.StartNew();
        var extension = loader.Device.Loader;
        while (true)
        {
            extension.UpdateLoader(loader);
            var result = extension.GetLoaderBatchResult(loader, batch);
            if (result != Result.NOT_READY) return result;
            if (clock.Elapsed > GpuTimeout) Assert.Fail($"batch {batch} is not complete after {GpuTimeout.TotalSeconds:0} s");
            Thread.Sleep(1);
        }
    }

    private static List<NriMessage> Snapshot(List<NriMessage> messages)
    {
        lock (messages) return [.. messages];
    }

    private static void AssertNoErrors(List<NriMessage> messages) => Assert.DoesNotContain(Snapshot(messages), m => m.IsError);

    private static void AssertRows(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, int rowPitch, int rowSize, int rowNum, string what)
    {
        for (var row = 0; row < rowNum; row++)
            Assert.True(expected.Slice(row * rowPitch, rowSize).SequenceEqual(actual.Slice(row * rowPitch, rowSize)), $"{what}, row {row}");
    }

    private sealed class HostMemory(int size) : IDisposable
    {
        private readonly byte* _data = (byte*)NativeMemory.AllocZeroed((nuint)size);

        public nint Address => (nint)_data;
        public Span<byte> Bytes => new(_data, size);

        public void Dispose() => NativeMemory.Free(_data);
    }

    /// <summary>Blocks of data in one temporary file or one block of host memory, whichever the loader reads.</summary>
    private sealed class Source(LoaderSource kind, NriLoaderExtension extension) : IDisposable
    {
        private readonly MemoryStream _content = new();
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"sharpnri-loader-ŋ-{Guid.NewGuid():N}.bin"); // not ASCII: NRI takes UTF-8
        private NriLoaderFile? _file;
        private HostMemory? _memory;

        public (long Offset, int Size) Add(byte[] block, bool oddOffset = false)
        {
            if (oddOffset) _content.Write(new byte[4096 + 13]);
            var offset = _content.Position;
            _content.Write(block);
            return (offset, block.Length);
        }

        public void Complete()
        {
            var content = _content.ToArray();
            if (kind == LoaderSource.FILE)
            {
                File.WriteAllBytes(_path, content);
                _file = extension.OpenLoaderFile(_path);
                Assert.Equal((ulong)content.Length, _file.Size);
            }
            else
            {
                _memory = new HostMemory(content.Length);
                content.CopyTo(_memory.Bytes);
            }
        }

        public NriLoaderRequest Request((long Offset, int Size) block, NriLoaderDestination destination, int decompressedSize = 0, int size = 0, ulong tag = 0) => new()
        {
            SrcFile = _file,
            SrcFileOffset = _file is null ? 0 : (ulong)block.Offset,
            SrcData = _memory is null ? 0 : _memory.Address + (nint)block.Offset,
            SrcSize = (uint)(size == 0 ? block.Size : size),
            Compression = decompressedSize == 0 ? LoaderCompression.NONE : LoaderCompression.GDEFLATE,
            DecompressedSize = (uint)decompressedSize,
            Dst = destination,
            CancellationTag = tag,
        };

        public void Dispose()
        {
            _file?.Dispose();
            _memory?.Dispose();
            if (kind == LoaderSource.FILE) File.Delete(_path);
        }
    }
}
