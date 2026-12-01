namespace SharpNRI.Native;

public partial struct VertexStreamDesc
{
    [NativeTypeName("uint16_t")]
    public ushort bindingSlot;

    [NativeTypeName("nri::VertexStreamStepRate")]
    public VertexStreamStepRate stepRate;

    /// <summary>fallback if "features.extendedDynamicState" is not supported</summary>
    [NativeTypeName("uint16_t")]
    public ushort stride;

    /// <summary>"PER_INSTANCE" streams advance every "instanceStepRate" instances (0 means 1). Values &gt; 1 require "features.instanceStepRate".</summary>
    [NativeTypeName("uint32_t")]
    public uint instanceStepRate;
}
