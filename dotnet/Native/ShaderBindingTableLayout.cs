namespace SharpNRI.Native;

public partial struct ShaderBindingTableLayout
{
    [NativeTypeName("uint64_t")]
    public ulong size;

    [NativeTypeName("nri::ShaderTableLayout")]
    public ShaderTableLayout raygen;

    [NativeTypeName("nri::ShaderTableLayout")]
    public ShaderTableLayout miss;

    [NativeTypeName("nri::ShaderTableLayout")]
    public ShaderTableLayout hit;

    [NativeTypeName("nri::ShaderTableLayout")]
    public ShaderTableLayout callable;
}
