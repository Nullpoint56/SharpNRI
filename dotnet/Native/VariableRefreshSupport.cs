namespace SharpNRI.Native;

/// <summary>VRR may be supported but inactive, or active because of another application</summary>
[NativeTypeName("uint8_t")]
public enum VariableRefreshSupport : byte
{
    UNKNOWN,
    UNSUPPORTED,
    SUPPORTED,
    MAX_NUM,
}
