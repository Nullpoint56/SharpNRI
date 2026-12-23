namespace SharpNRI.Native;

/// <summary>Requires "features.loader". It's "false" only if something mandatory is missing (D3D12: DirectStorage can't be loaded, METAL: not implemented), decompression is always supported because of the CPU path Threadsafe: no, calls using the same "Loader" must be synchronized externally, but different loaders can be used in different threads - "OpenLoaderFile", "CloseLoaderFile" and "GetLoaderFileSize" are threadsafe - "UpdateLoader" must be synchronized with other usages of "LoaderDesc::queue" (as with "QueueSubmit") - "DecompressLoaderRequest" is threadsafe, but must be not in progress in "DestroyLoader"</summary>
public unsafe partial struct LoaderInterface
{
    [NativeTypeName("Result (*)(Device &, const LoaderDesc &, Loader *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, LoaderDesc*, Loader**, Result> CreateLoader;

    /// <summary>all batches must be completed, if the loader has not failed (see "UpdateLoader")</summary>
    [NativeTypeName("void (*)(Loader *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, void> DestroyLoader;

    /// <summary>Files can be used by all loaders. Windows: an open file can't be overwritten, replaced or deleted "path" is in UTF-8</summary>
    [NativeTypeName("Result (*)(Device &, const char *, LoaderFile *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, sbyte*, LoaderFile**, Result> OpenLoaderFile;

    /// <summary>all batches using the file must be completed or their loader destroyed</summary>
    [NativeTypeName("void (*)(LoaderFile *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<LoaderFile*, void> CloseLoaderFile;

    [NativeTypeName("uint64_t (*)(const LoaderFile &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<LoaderFile*, ulong> GetLoaderFileSize;

    /// <summary>What is really used</summary>
    [NativeTypeName("void (*)(const Loader &, LoaderProps &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, LoaderProps*, void> GetLoaderProps;

    [NativeTypeName("LoaderDecompressionPath (*)(const Loader &, LoaderCompression) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, LoaderCompression, LoaderDecompressionPath> GetLoaderDecompressionPath;

    /// <summary>Starts loading. If "queuedRequestMaxNum" gets exceeded, nothing is submitted and "NOT_READY" is returned: call "UpdateLoader" and try again</summary>
    [NativeTypeName("Result (*)(Loader &, const LoaderBatchDesc &, LoaderBatch &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, LoaderBatchDesc*, ulong*, Result> SubmitLoaderBatch;

    /// <summary>Advances pending batches without waiting If it fails, the loader can't be used anymore and doesn't signal "signalFences" of pending batches ("GetFenceValue" can return "UINT64_MAX" if the device is lost, i.e. check "GetLoaderBatchResult"): wait for idle, stop using "DecompressLoaderRequest", call "DestroyLoader" and only then "CloseLoaderFile"</summary>
    [NativeTypeName("Result (*)(Loader &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, Result> UpdateLoader;

    /// <summary>Decompresses the next request on the CPU, "false" - nothing to do at the moment. Requires "enableManualDecompression" Batches needing CPU decompression don't complete without it, even if canceled: call it after "UpdateLoader" while batches are pending, from any number of threads "HOST_MEMORY" destinations (except D3D12) and unsupported D3D11 textures need it, even if "GetLoaderDecompressionPath" returns a GPU path</summary>
    [NativeTypeName("bool (*)(Loader &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, byte> DecompressLoaderRequest;

    /// <summary>"NOT_READY" - pending, "SUCCESS" - completed, "EXT_ERROR" - completed, but some requests have failed and their destinations are undefined (details are reported), otherwise the loader has failed (see "UpdateLoader") Can be used for the last "queuedRequestMaxNum" batches</summary>
    [NativeTypeName("Result (*)(Loader &, LoaderBatch) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, ulong, Result> GetLoaderBatchResult;

    /// <summary>Cancels pending requests, if "(cancellationTag &amp; mask) == value". A canceled request is not a failure, but its destination is undefined</summary>
    [NativeTypeName("void (*)(Loader &, uint64_t, uint64_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Loader*, ulong, ulong, void> CancelLoaderRequests;
}
