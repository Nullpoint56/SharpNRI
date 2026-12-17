namespace SharpNRI.Native;

/// <summary>Threadsafe: yes</summary>
public unsafe partial struct HelperInterface
{
    /// <summary>One-off uploads. Use "NRIStreamer" for streaming</summary>
    [NativeTypeName("Result (*)(Queue &, const TextureUploadDesc *, uint32_t, const BufferUploadDesc *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Queue*, TextureUploadDesc*, uint, BufferUploadDesc*, uint, Result> UploadData;

    /// <summary>Information about video memory</summary>
    [NativeTypeName("Result (*)(const Device &, MemoryLocation, VideoMemoryInfo &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, MemoryLocation, VideoMemoryInfo*, Result> QueryVideoMemoryInfo;
}
