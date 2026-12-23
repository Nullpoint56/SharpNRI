namespace SharpNRI.Native;

[NativeTypeName("uint8_t")]
public enum LoaderPriority : byte
{
    NORMAL,
    LOW,
    HIGH,
    REALTIME,
    MAX_NUM,
}
