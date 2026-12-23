namespace SharpNRI.Native;

[NativeTypeName("uint8_t")]
public enum LoaderSource : byte
{
    /// <summary>"LoaderRequestDesc::srcFile"</summary>
    FILE,
    /// <summary>"LoaderRequestDesc::srcData"</summary>
    HOST_MEMORY,
    MAX_NUM,
}
