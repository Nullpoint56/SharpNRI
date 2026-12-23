namespace SharpNRI.Native;

[NativeTypeName("uint8_t")]
public enum LoaderDestination : byte
{
    /// <summary>"dst.hostMemory"</summary>
    HOST_MEMORY,
    /// <summary>"dst.buffer"</summary>
    BUFFER,
    /// <summary>"dst.textureRegion"</summary>
    TEXTURE_REGION,
    /// <summary>"dst.textureMips" (use it for packed mips of sparse textures)</summary>
    TEXTURE_MIPS,
    /// <summary>"dst.textureRegion" (standard mips only, see "TextureSparseDesc"), requires "tiers.sparseResources != 0"</summary>
    SPARSE_TEXTURE_TILES,
    MAX_NUM,
}
