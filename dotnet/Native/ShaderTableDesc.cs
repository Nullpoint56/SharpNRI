namespace SharpNRI.Native;

public unsafe partial struct ShaderTableDesc
{
    [NativeTypeName("const ShaderRecord *")]
    public ShaderRecord* records;

    [NativeTypeName("uint32_t")]
    public uint recordNum;
}
