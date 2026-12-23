namespace SharpNRI.Native;

/// <summary>Real decompression (constant during the lifetime of the loader) Corrupted data is reported as a failure, except "GPU_DRIVER" and D3D12 "GPU_SHADER": it's not detected and can even lead to "DEVICE_LOST"</summary>
[NativeTypeName("uint8_t")]
public enum LoaderDecompressionPath : byte
{
    /// <summary>for "LoaderCompression::NONE"</summary>
    NONE,
    /// <summary>in "UpdateLoader" (D3D12: in threads of DirectStorage, if "LoaderDecompression::CPU" is not requested)</summary>
    CPU,
    GPU_SHADER,
    GPU_DRIVER,
    MAX_NUM,
}
