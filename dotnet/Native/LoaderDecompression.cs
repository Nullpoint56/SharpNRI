namespace SharpNRI.Native;

/// <summary>Desired decompression: if not available, the next one is used in this order "GPU_SHADER =&gt; GPU_DRIVER =&gt; CPU" (D3D12: DirectStorage prefers the driver)</summary>
[NativeTypeName("uint8_t")]
public enum LoaderDecompression : byte
{
    /// <summary>best available</summary>
    AUTO,
    /// <summary>driver or shader ("WARNING" is reported if the CPU has to be used)</summary>
    GPU,
    /// <summary>never use the GPU</summary>
    CPU,
    MAX_NUM,
}
