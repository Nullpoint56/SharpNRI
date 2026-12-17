namespace SharpNRI.Native;

/// <summary>Threadsafe: yes by default (see "NRI_STREAMER_THREAD_SAFE" CMake option) Different batches can be populated concurrently; using the same batch concurrently requires external synchronization</summary>
public unsafe partial struct StreamerInterface
{
    [NativeTypeName("Result (*)(Device &, const StreamerDesc &, Streamer *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, StreamerDesc*, Streamer**, Result> CreateStreamer;

    [NativeTypeName("void (*)(Streamer *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, void> DestroyStreamer;

    /// <summary>Statically allocated (never changes)</summary>
    [NativeTypeName("Buffer *(*)(Streamer &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, Buffer*> GetStreamerConstantBuffer;

    /// <summary>(HOST) Streams data to a constant buffer. Returns "offset" in "GetStreamerConstantBuffer" for direct usage in the current frame</summary>
    [NativeTypeName("uint64_t (*)(Streamer &, const void *, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, void*, uint, ulong> StreamConstantData;

    /// <summary>(HOST) The returned pointer stays valid until the ring wraps. "placementAlignment" must be a power of two, with 0 treated as 1</summary>
    [NativeTypeName("void *(*)(Streamer &, const void *, uint64_t, uint32_t) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, void*, ulong, uint, void*> StreamHostData;

    /// <summary>Copy batch identifier (unconsumed batches are discarded by "EndStreamerFrame")</summary>
    [NativeTypeName("StreamerCopyBatch (*)(Streamer &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, ulong> BeginStreamerCopyBatch;

    /// <summary>(HOST) Stream data to a dynamic buffer. Return "buffer &amp; offset" for direct usage in the current frame, or a "NULL" buffer on failure</summary>
    [NativeTypeName("BufferOffset (*)(Streamer &, const StreamBufferDataDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, StreamBufferDataDesc*, BufferOffset> StreamBufferData;

    [NativeTypeName("BufferOffset (*)(Streamer &, const StreamTextureDataDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, StreamTextureDataDesc*, BufferOffset> StreamTextureData;

    /// <summary>Command buffer { (DEVICE) Destinations must be in "COPY_DESTINATION" state. The call consumes "copyBatch"</summary>
    [NativeTypeName("void (*)(CommandBuffer &, Streamer &, StreamerCopyBatch) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, Streamer*, ulong, void> CmdCopyStreamedData;

    /// <summary>(HOST) Call once at the end of the frame. Unconsumed copy batches are discarded</summary>
    [NativeTypeName("void (*)(Streamer &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Streamer*, void> EndStreamerFrame;
}
