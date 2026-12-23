namespace SharpNRI.Native;

public partial struct ShaderTableLayout
{
    [NativeTypeName("uint64_t")]
    public ulong offset;

    [NativeTypeName("uint64_t")]
    public ulong size;

    [NativeTypeName("uint64_t")]
    public ulong stride;
}
