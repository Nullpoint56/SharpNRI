namespace SharpNRI.Native;

public partial struct ShaderBindingTableDesc
{
    /// <summary>= "RayTracingPipelineDesc::shaderRecord.size"</summary>
    [NativeTypeName("uint32_t")]
    public uint recordDataSize;

    [NativeTypeName("nri::ShaderRecord")]
    public ShaderRecord raygen;

    [NativeTypeName("nri::ShaderTableDesc")]
    public ShaderTableDesc miss;

    [NativeTypeName("nri::ShaderTableDesc")]
    public ShaderTableDesc hit;

    [NativeTypeName("nri::ShaderTableDesc")]
    public ShaderTableDesc callable;
}
