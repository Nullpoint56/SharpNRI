namespace SharpNRI.Native;

/// <summary>Available if "nriGetInterface" succeeds (requires "tiers.tiledResources != 0") Threadsafe: "GetTextureTiling" - yes, "QueueBindTiles" - no (as "QueueSubmit")</summary>
public unsafe partial struct TilingInterface
{
    [NativeTypeName("void (*)(const Texture &, TextureTilingDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Texture*, TextureTilingDesc*, void> GetTextureTiling;

    /// <summary>Binds tiles on a "GRAPHICS" queue ("COMPUTE" / "COPY": see "features.bindTilesOnCompute" / "features.bindTilesOnCopy"): - ordered with other work only by "waitFences" and "signalFences" (VK: not ordered with "QueueSubmit" on the same queue), i.e. work using the new tiles must wait for a signal fence, and the binding must wait for work still using the old ones - a tile must not be bound more than once in one call - D3D12: consecutive bindings of the same resource to the same memory go into one "UpdateTileMappings" call (group them, each call has a fixed cost)</summary>
    [NativeTypeName("Result (*)(Queue &, const BindTilesDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Queue*, BindTilesDesc*, Result> QueueBindTiles;
}
