namespace SharpNRI.Native;

/// <summary>Real decompression (constant during the lifetime of the loader) Compressed data must be valid, checking the integrity is up to the app: only some problems are detected and reported as a failure, others lead to wrong data, a crash or "DEVICE_LOST"</summary>
[NativeTypeName("uint8_t")]
public enum LoaderDecompressionPath : byte
{
    /// <summary>for "LoaderCompression::NONE"</summary>
    NONE,
    /// <summary>in "UpdateLoader" or "DecompressLoaderRequest" (D3D12: in threads of DirectStorage, if "LoaderDecompression::CPU" is not requested)</summary>
    CPU,
    GPU_SHADER,
    GPU_DRIVER,
    MAX_NUM,
}
