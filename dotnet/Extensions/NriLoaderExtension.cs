// L3 — the Loader extension (NRILoader.h).
//
// Loads optionally GDEFLATE-compressed data from files or host memory into buffers, textures, sparse
// tiles and host memory. D3D12: DirectStorage, whose two DLLs the application ships (without them
// features.loader is 0 and the extension is absent). Vulkan: the OS's file reads, and the driver
// (VK_EXT_memory_decompression), a compute shader or the CPU for decompression.
//
// NRI's usage contract, from the header:
//  - create a loader, open files, submit requests in batches;
//  - call UpdateLoader regularly while batches are pending: NRI has no threads, so finished reads are
//    decompressed on the CPU and submitted to the GPU only there (CPU decompression can be moved to the
//    application's threads: EnableManualDecompression, DecompressLoaderRequest). Waiting on the host for
//    a batch's signal fence on the thread that has to call UpdateLoader is a deadlock;
//  - fences are signaled even if requests failed: check GetLoaderBatchResult before using the data;
//  - the loader records no barriers: textures must be in { NONE, GENERAL, ALL } until the batch
//    completes, buffers must not be in use.
// Calls with the same loader need external synchronization, except DecompressLoaderRequest; different
// loaders are independent. Files can be opened, closed and used by any loader on any thread.
//
// A loader and a file are NriObjects counted against the device like any other. Requests are small
// readonly structs turned into the native array the loader keeps for them, so submitting and polling
// allocate nothing.

using System.Runtime.InteropServices;
using SharpNRI.Interop;
using SharpNRI.Native;

namespace SharpNRI;

/// <summary><c>LoaderDesc</c> naming the wrapper.</summary>
public readonly record struct NriLoaderDesc
{
    public NriLoaderDesc() { }

    /// <summary>
    /// Executes copies and decompression: a <c>GRAPHICS</c> or <c>COMPUTE</c> queue. D3D12 ignores it
    /// (DirectStorage has its own queues), but still wants one. <see cref="NriLoaderExtension.UpdateLoader"/>
    /// submits to it, so that call needs the same synchronization as the queue's other submits.
    /// </summary>
    public required NriQueue Queue { get; init; }

    /// <summary>Where every request of this loader reads from: files or host memory.</summary>
    public LoaderSource Source { get; init; } = LoaderSource.FILE;

    /// <summary>Between loaders. D3D12 only; anything but <c>NORMAL</c> is ignored with a warning on Vulkan.</summary>
    public LoaderPriority Priority { get; init; }

    /// <summary>
    /// What decompresses. When it is not available, NRI falls back in the order driver, shader, CPU, and
    /// warns when <c>GPU</c> ends on the CPU; <see cref="NriLoaderExtension.GetLoaderDecompressionPath"/>
    /// tells what is used.
    /// </summary>
    public LoaderDecompression Decompression { get; init; }

    /// <summary>Requests in flight, 1 to 4032.</summary>
    public uint QueuedRequestMaxNum { get; init; } = 256;

    /// <summary>
    /// The staging buffer's size in bytes, which is also the largest request, before and after
    /// decompression; 32 MB when 0. <see cref="NriLoaderExtension.GetLoaderProps"/> tells the real one:
    /// D3D12 has one for every loader in the process, which changes only while there are none.
    /// </summary>
    public uint StagingBufferSize { get; init; }

    /// <summary>
    /// CPU decompression happens only in <see cref="NriLoaderExtension.DecompressLoaderRequest"/>, on
    /// whichever threads call it, and not in <see cref="NriLoaderExtension.UpdateLoader"/>. Needs up to
    /// <see cref="StagingBufferSize"/> bytes of host memory more. Without effect on what the GPU decompresses.
    /// </summary>
    public bool EnableManualDecompression { get; init; }
}

/// <summary>Where a request writes: one of the factories, by <see cref="LoaderDestination"/>.</summary>
/// <remarks>The data must have exactly the destination's size, in the layout each factory names.</remarks>
public readonly unsafe struct NriLoaderDestination
{
    private readonly NriBuffer _buffer;
    private readonly NriTexture _texture;
    private readonly TextureRegionDesc _region;
    private readonly nint _data;
    private readonly ulong _offset;
    private readonly uint _size;
    private readonly ushort _mipOffset, _mipNum, _layerOffset;

    /// <summary>Which factory made this.</summary>
    public LoaderDestination Type { get; }

    private NriLoaderDestination(LoaderDestination type, nint data = 0, NriBuffer buffer = default, ulong offset = 0, uint size = 0,
        NriTexture texture = default, in TextureRegionDesc region = default, ushort mipOffset = 0, ushort mipNum = 0, ushort layerOffset = 0)
    {
        Type = type;
        _data = data;
        _buffer = buffer;
        _offset = offset;
        _size = size;
        _texture = texture;
        _region = region;
        _mipOffset = mipOffset;
        _mipNum = mipNum;
        _layerOffset = layerOffset;
    }

    /// <summary>
    /// Host memory, valid (native or pinned) until the batch completes: NRI writes it from
    /// <see cref="NriLoaderExtension.UpdateLoader"/>, on D3D12 from DirectStorage's threads.
    /// </summary>
    public static NriLoaderDestination HostMemory(nint data, uint size) => new(LoaderDestination.HOST_MEMORY, data, size: size);

    /// <summary>A range of a <c>DEVICE</c> buffer, not in use until the batch completes.</summary>
    public static NriLoaderDestination Buffer(NriBuffer buffer, ulong offset, uint size) =>
        new(LoaderDestination.BUFFER, buffer: buffer, offset: offset, size: size);

    /// <summary>
    /// A region of one mip. Rows of the data start at multiples of 256 bytes, the last one not padded, as
    /// <c>ID3D12Device::GetCopyableFootprints</c> lays them out.
    /// </summary>
    public static NriLoaderDestination TextureRegion(NriTexture texture, in TextureRegionDesc region) =>
        new(LoaderDestination.TEXTURE_REGION, texture: texture, region: region);

    /// <summary>
    /// Whole mips of one layer (<see cref="NriApi.REMAINING"/> for all from <paramref name="mipOffset"/>),
    /// the packed mips of a sparse texture among them. Each mip starts at a multiple of 512 bytes, with
    /// rows aligned to 256.
    /// </summary>
    public static NriLoaderDestination TextureMips(NriTexture texture, ushort mipOffset = 0, ushort mipNum = NriApi.REMAINING, ushort layerOffset = 0) =>
        new(LoaderDestination.TEXTURE_MIPS, texture: texture, mipOffset: mipOffset, mipNum: mipNum, layerOffset: layerOffset);

    /// <summary>
    /// Tiles of a standard mip of a sparse texture, bound before: signal a fence in
    /// <see cref="NriSparseExtension.BindSparseMemory"/> and pass it as the batch's wait fence.
    /// <see cref="NriApi.SPARSE_TILE_SIZE"/> bytes per tile with tightly packed rows, in x, then y, then z order.
    /// </summary>
    public static NriLoaderDestination SparseTextureTiles(NriTexture texture, in TextureRegionDesc region) =>
        new(LoaderDestination.SPARSE_TEXTURE_TILES, texture: texture, region: region);

    internal void ToNative(ref LoaderRequestDesc desc)
    {
        desc.dstType = Type;
        switch (Type)
        {
            case LoaderDestination.HOST_MEMORY:
                desc.dst.hostMemory = new LoaderHostMemoryDesc { data = (void*)_data, size = _size };
                break;
            case LoaderDestination.BUFFER:
                desc.dst.buffer = new LoaderBufferDesc { buffer = _buffer.Live, offset = _offset, size = _size };
                break;
            case LoaderDestination.TEXTURE_MIPS:
                desc.dst.textureMips = new LoaderTextureMipsDesc { texture = _texture.Live, mipOffset = _mipOffset, mipNum = _mipNum, layerOffset = _layerOffset };
                break;
            default:
                desc.dst.textureRegion = new LoaderTextureRegionDesc { texture = _texture.Live, region = _region };
                break;
        }
    }
}

/// <summary><c>LoaderRequestDesc</c> naming the wrappers: one read into one destination.</summary>
public readonly unsafe struct NriLoaderRequest
{
    /// <summary>For a loader with <see cref="LoaderSource.FILE"/>: the file, open until the batch completes.</summary>
    public NriLoaderFile? SrcFile { get; init; }

    /// <summary>In bytes. Any offset; reads from multiples of 4096 need no padding.</summary>
    public ulong SrcFileOffset { get; init; }

    /// <summary>For a loader with <see cref="LoaderSource.HOST_MEMORY"/>: the data, valid (native or pinned) until the batch completes.</summary>
    public nint SrcData { get; init; }

    /// <summary>Bytes to read, before decompression.</summary>
    public uint SrcSize { get; init; }

    /// <summary>
    /// <c>GDEFLATE</c> is the "TileStream" format DirectStorage's <c>IDStorageCompressionCodec</c> and
    /// NVIDIA's GDeflate library write: the same file loads on every backend.
    /// </summary>
    public LoaderCompression Compression { get; init; }

    /// <summary>With a <see cref="Compression"/>: the size of the data it holds.</summary>
    public uint DecompressedSize { get; init; }

    public NriLoaderDestination Dst { get; init; }

    /// <summary>For <see cref="NriLoaderExtension.CancelLoaderRequests"/>.</summary>
    public ulong CancellationTag { get; init; }

    internal LoaderRequestDesc ToNative()
    {
        var desc = new LoaderRequestDesc
        {
            srcFile = SrcFile is null ? null : SrcFile.Raw,
            srcFileOffset = SrcFileOffset,
            srcData = (void*)SrcData,
            srcSize = SrcSize,
            compression = Compression,
            decompressedSize = DecompressedSize,
            cancellationTag = CancellationTag,
        };
        Dst.ToNative(ref desc);
        return desc;
    }
}

/// <summary>A file requests read from. Opened by <see cref="NriLoaderExtension.OpenLoaderFile"/>; dispose it once no pending batch reads it.</summary>
public sealed unsafe class NriLoaderFile : NriObject
{
    private readonly NriLoaderExtension _extension;

    internal NriLoaderFile(NriLoaderExtension extension, LoaderFile* handle, ulong size) : base(handle, "NriLoaderFile")
    {
        _extension = extension;
        Size = size;
        extension.Device.ChildCreated();
    }

    public override NriDevice Device => _extension.Device;

    /// <summary><c>GetLoaderFileSize</c>: in bytes, when it was opened.</summary>
    public ulong Size { get; }

    internal LoaderFile* Raw => (LoaderFile*)Handle;

    private protected override void Destroy(void* handle) => _extension.CloseLoaderFile((LoaderFile*)handle);
}

/// <summary>
/// A loader. Created by <see cref="NriLoaderExtension.CreateLoader"/>. Disposal throws while a batch is
/// pending: NRI wants every batch completed first, so keep calling <see cref="NriLoaderExtension.UpdateLoader"/>.
/// </summary>
public sealed unsafe class NriLoader : NriObject
{
    private readonly NriLoaderExtension _extension;
    private readonly LoaderRequestDesc* _requests;

    internal NriLoader(NriLoaderExtension extension, Loader* handle, in NriLoaderDesc desc) : base(handle, "NriLoader")
    {
        _extension = extension;
        Desc = desc;
        _requests = (LoaderRequestDesc*)NativeMemory.Alloc(desc.QueuedRequestMaxNum, (nuint)sizeof(LoaderRequestDesc));
        extension.Device.ChildCreated();
    }

    public override NriDevice Device => _extension.Device;

    /// <summary>The desc the loader was created with.</summary>
    public NriLoaderDesc Desc { get; }

    internal Loader* Raw => (Loader*)Handle;

    /// <summary>The native form of one submit's requests: calls with the same loader are externally synchronized.</summary>
    internal LoaderRequestDesc* Requests => _requests;

    internal ulong LastBatch { get; set; }

    private protected override void BeforeDestroy()
    {
        if (LastBatch != 0 && _extension.IsPending(this, LastBatch))
            throw new InvalidOperationException($"the loader has pending batches (the last one is {LastBatch}): call UpdateLoader until GetLoaderBatchResult no longer answers NOT_READY");
    }

    private protected override void Destroy(void* handle)
    {
        _extension.DestroyLoader((Loader*)handle);
        NativeMemory.Free(_requests);
    }
}

/// <summary>NRI's <c>LoaderInterface</c>. Acquire through <see cref="NriDevice.Loader"/>.</summary>
public sealed unsafe class NriLoaderExtension
{
    private readonly LoaderInterface _table;

    internal NriLoaderExtension(NriDevice device, in LoaderInterface table)
    {
        Device = device;
        _table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriLoaderExtension? extension)
    {
        if (InterfaceTable.TryAcquire<LoaderInterface>(device.Raw, "LoaderInterface", out var table))
        {
            extension = new NriLoaderExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    public NriLoader CreateLoader(in NriLoaderDesc desc)
    {
        var native = new LoaderDesc
        {
            queue = desc.Queue is null ? null : desc.Queue.Raw,
            source = desc.Source,
            priority = desc.Priority,
            decompression = desc.Decompression,
            queuedRequestMaxNum = desc.QueuedRequestMaxNum,
            stagingBufferSize = desc.StagingBufferSize,
            enableManualDecompression = (byte)(desc.EnableManualDecompression ? 1 : 0),
        };
        Loader* handle = null;
        NriException.Check(_table.CreateLoader(Device.Raw, &native, &handle), "CreateLoader");
        return new NriLoader(this, handle, desc);
    }

    internal void DestroyLoader(Loader* loader) => _table.DestroyLoader(loader);

    /// <summary>Opens a file for reading, for every loader of the device. A missing one is an <see cref="NriExternalException"/> with the OS's error code. Thread safe.</summary>
    public NriLoaderFile OpenLoaderFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var utf8 = new Utf8.Scoped(path);
        LoaderFile* handle = null;
        NriException.Check(_table.OpenLoaderFile(Device.Raw, utf8, &handle), "OpenLoaderFile");
        return new NriLoaderFile(this, handle, _table.GetLoaderFileSize(handle));
    }

    internal void CloseLoaderFile(LoaderFile* file) => _table.CloseLoaderFile(file);

    /// <summary>What the loader really uses: the staging buffer's size, which is the largest request too, and the requests in flight.</summary>
    public LoaderProps GetLoaderProps(NriLoader loader)
    {
        LoaderProps props;
        _table.GetLoaderProps(loader.Raw, &props);
        return props;
    }

    /// <summary>
    /// What decompresses <paramref name="compression"/>, the same for the loader's whole life. Compressed
    /// data must be valid, on every path: some damage fails the request, other damage goes unnoticed and
    /// gives wrong data, a crash or a lost device. Checking it is the application's part.
    /// </summary>
    public LoaderDecompressionPath GetLoaderDecompressionPath(NriLoader loader, LoaderCompression compression) =>
        _table.GetLoaderDecompressionPath(loader.Raw, compression);

    /// <summary>
    /// Starts loading, or answers <c>false</c> (NRI's <c>NOT_READY</c>) with nothing submitted when more
    /// than <c>queuedRequestMaxNum</c> requests would be in flight: call <see cref="UpdateLoader"/> and try again.
    /// No heap allocation.
    /// </summary>
    /// <param name="loader">The loader.</param>
    /// <param name="requests">At least one, at most <c>queuedRequestMaxNum</c>.</param>
    /// <param name="batch">For <see cref="GetLoaderBatchResult"/>; never 0 on success.</param>
    /// <param name="waitFence">Destinations are not written before it reaches its value (stages are ignored): the GPU's last use of what is overwritten, or a sparse binding. Reading starts at once.</param>
    /// <param name="signalFences">Signaled when this and every earlier batch of the loader completed, also when requests failed (stages are ignored); 64 at most.</param>
    public bool TrySubmitLoaderBatch(NriLoader loader, ReadOnlySpan<NriLoaderRequest> requests, out ulong batch, NriFenceSubmit? waitFence = null, ReadOnlySpan<NriFenceSubmit> signalFences = default)
    {
        batch = 0;
        var raw = loader.Raw;
        if ((uint)requests.Length > loader.Desc.QueuedRequestMaxNum)
            throw new ArgumentException($"{requests.Length} requests in one batch; the loader was created for {loader.Desc.QueuedRequestMaxNum} in flight (QueuedRequestMaxNum)", nameof(requests));

        var native = loader.Requests;
        for (var i = 0; i < requests.Length; i++) native[i] = requests[i].ToNative();

        var waitDesc = waitFence is { } wait ? wait.ToNative() : default;
        var signalDescs = stackalloc FenceSubmitDesc[signalFences.Length];
        for (var i = 0; i < signalFences.Length; i++) signalDescs[i] = signalFences[i].ToNative();

        var desc = new LoaderBatchDesc
        {
            waitFence = waitFence is null ? null : &waitDesc,
            requests = native,
            requestNum = (uint)requests.Length,
            signalFences = signalDescs,
            signalFenceNum = (uint)signalFences.Length,
        };
        ulong submitted;
        var result = _table.SubmitLoaderBatch(raw, &desc, &submitted);
        if (result == Result.NOT_READY)
        {
            NriException.ClearReported();
            return false;
        }
        NriException.Check(result, "SubmitLoaderBatch");
        loader.LastBatch = batch = submitted;
        return true;
    }

    /// <summary>
    /// Moves pending batches forward without waiting; call it regularly (once a frame) while any is pending.
    /// With CPU decompression it does that work and can take a while;
    /// <see cref="NriLoaderDesc.EnableManualDecompression"/> moves it to <see cref="DecompressLoaderRequest"/>.
    /// </summary>
    public void UpdateLoader(NriLoader loader) => NriException.Check(_table.UpdateLoader(loader.Raw), "UpdateLoader");

    /// <summary>
    /// Decompresses the loader's next request on the CPU, on the calling thread; <c>false</c> when there is
    /// nothing to do at the moment. For a loader with <see cref="NriLoaderDesc.EnableManualDecompression"/>,
    /// whose batches do not complete without it: call it after <see cref="UpdateLoader"/> while any is pending.
    /// Thread safe, from any number of threads at once and beside the loader's other calls, except its disposal.
    /// </summary>
    public bool DecompressLoaderRequest(NriLoader loader) => _table.DecompressLoaderRequest(loader.Raw) != 0;

    /// <summary>
    /// <c>NOT_READY</c>: pending. <c>SUCCESS</c>: completed. <c>EXT_ERROR</c>: completed, but requests failed
    /// and their destinations are undefined; the message handler got each reason. Anything else throws. For
    /// the last <c>queuedRequestMaxNum</c> batches.
    /// </summary>
    public Result GetLoaderBatchResult(NriLoader loader, ulong batch)
    {
        var result = _table.GetLoaderBatchResult(loader.Raw, batch);
        if (result is not (Result.SUCCESS or Result.NOT_READY or Result.EXT_ERROR)) NriException.Check(result, "GetLoaderBatchResult");
        NriException.ClearReported();
        return result;
    }

    /// <summary>
    /// Cancels pending requests with <c>(CancellationTag &amp; mask) == value</c>. Their batches still complete
    /// and signal, a canceled request is not a failure, and its destination is undefined.
    /// </summary>
    public void CancelLoaderRequests(NriLoader loader, ulong mask, ulong value) => _table.CancelLoaderRequests(loader.Raw, mask, value);

    /// <summary>For disposal: a lost device completes nothing any more, so only NOT_READY refuses it.</summary>
    internal bool IsPending(NriLoader loader, ulong batch)
    {
        var result = _table.GetLoaderBatchResult(loader.Raw, batch);
        NriException.ClearReported();
        return result == Result.NOT_READY;
    }
}

public sealed unsafe partial class NriDevice
{
    private NriLoaderExtension? _loader;
    private bool _loaderProbed;

    /// <summary>The Loader extension, or null when the device lacks it (<c>features.loader</c>): on D3D12 when DirectStorage's DLLs are not beside the application.</summary>
    public NriLoaderExtension? TryLoader
    {
        get
        {
            if (!_loaderProbed)
            {
                NriLoaderExtension.TryAcquire(this, out var e);
                _loader = e;
                _loaderProbed = true;
            }
            return _loader;
        }
    }

    /// <summary>The Loader extension. Throws <see cref="NriUnsupportedException"/> when absent.</summary>
    public NriLoaderExtension Loader =>
        TryLoader ?? throw new NriUnsupportedException("nriGetInterface(LoaderInterface)");
}
