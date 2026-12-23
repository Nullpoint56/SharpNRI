using System.Runtime.InteropServices;

namespace SharpNRI.Native;

public unsafe partial struct LoaderRequestDesc
{
    /// <summary>Source for "LoaderSource::FILE"</summary>
    [NativeTypeName("const LoaderFile *")]
    public LoaderFile* srcFile;

    [NativeTypeName("uint64_t")]
    public ulong srcFileOffset;

    /// <summary>for "LoaderSource::HOST_MEMORY", must be valid until the batch completes</summary>
    [NativeTypeName("const void *")]
    public void* srcData;

    /// <summary>in bytes (before decompression)</summary>
    [NativeTypeName("uint32_t")]
    public uint srcSize;

    /// <summary>Decompression</summary>
    [NativeTypeName("nri::LoaderCompression")]
    public LoaderCompression compression;

    /// <summary>in bytes, if "compression != NONE"</summary>
    [NativeTypeName("uint32_t")]
    public uint decompressedSize;

    /// <summary>Destination</summary>
    [NativeTypeName("nri::LoaderDestination")]
    public LoaderDestination dstType;

    [NativeTypeName("__AnonymousRecord_NRILoader_L143_C5")]
    public _dst_e__Union dst;

    /// <summary>Cancellation see "CancelLoaderRequests"</summary>
    [NativeTypeName("uint64_t")]
    public ulong cancellationTag;

    [StructLayout(LayoutKind.Explicit)]
    public partial struct _dst_e__Union
    {
        [FieldOffset(0)]
        [NativeTypeName("nri::LoaderHostMemoryDesc")]
        public LoaderHostMemoryDesc hostMemory;

        [FieldOffset(0)]
        [NativeTypeName("nri::LoaderBufferDesc")]
        public LoaderBufferDesc buffer;

        [FieldOffset(0)]
        [NativeTypeName("nri::LoaderTextureRegionDesc")]
        public LoaderTextureRegionDesc textureRegion;

        [FieldOffset(0)]
        [NativeTypeName("nri::LoaderTextureMipsDesc")]
        public LoaderTextureMipsDesc textureMips;
    }
}
