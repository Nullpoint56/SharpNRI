namespace SharpNRI.Native;

public unsafe partial struct ComputePipelineDesc
{
    [NativeTypeName("const PipelineLayout *")]
    public PipelineLayout* pipelineLayout;

    [NativeTypeName("nri::ShaderDesc")]
    public ShaderDesc shader;

    [NativeTypeName("nri::ComputePipelineBits")]
    public ComputePipelineBits flags;

    [NativeTypeName("nri::Robustness")]
    public Robustness robustness;

    /// <summary>uses a cached blob on a hit and stores the result on a miss</summary>
    [NativeTypeName("const PipelineCache *")]
    public PipelineCache* cache;

    /// <summary>VK: requested wave size; 0 = driver choice, ignored if unsupported (D3D12: use "[WaveSize]" in the shader)</summary>
    [NativeTypeName("uint32_t")]
    public uint waveLaneNum;
}
