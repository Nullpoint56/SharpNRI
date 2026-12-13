namespace SharpNRI.Native;

/// <summary>Available if "nriGetInterface" succeeds (requires "tiers.tiledResources != 0") Threadsafe: "GetTextureTiling" - yes, "QueueBindTiles" - no (as "QueueSubmit")</summary>
public unsafe partial struct TilingInterface
{
    [NativeTypeName("void (*)(const Texture &, TextureTilingDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, TextureTilingDesc*, void> GetTextureTiling;

    /// <summary>Ordered with other work on the queue, as "QueueSubmit"; not on video queues (VK: requires a queue family with "VK_QUEUE_SPARSE_BINDING_BIT", otherwise "UNSUPPORTED")</summary>
    [NativeTypeName("Result (*)(Queue &, const BindTilesDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Queue*, BindTilesDesc*, Result> QueueBindTiles;
}
