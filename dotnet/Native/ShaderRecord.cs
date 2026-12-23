namespace SharpNRI.Native;

public unsafe partial struct ShaderRecord
{
    [NativeTypeName("uint32_t")]
    public uint shaderGroupIndex;

    /// <summary>"ShaderBindingTableDesc::recordDataSize" bytes</summary>
    [NativeTypeName("const void *")]
    public void* data;
}
