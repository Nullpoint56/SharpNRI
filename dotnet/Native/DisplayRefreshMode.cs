namespace SharpNRI.Native;

/// <summary>Refresh operation in the current display configuration</summary>
[NativeTypeName("uint8_t")]
public enum DisplayRefreshMode : byte
{
    UNKNOWN,
    FIXED,
    VARIABLE,
    MAX_NUM,
}
