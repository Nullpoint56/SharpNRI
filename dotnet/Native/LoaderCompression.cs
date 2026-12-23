namespace SharpNRI.Native;

[NativeTypeName("uint8_t")]
public enum LoaderCompression : byte
{
    NONE,
    GDEFLATE,
    MAX_NUM,
}
