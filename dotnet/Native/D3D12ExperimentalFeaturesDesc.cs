namespace SharpNRI.Native;

/// <summary>For a nonzero count, "configurationData" and "configurationSizes" must either both be NULL or both be provided</summary>
public unsafe partial struct D3D12ExperimentalFeaturesDesc
{
    /// <summary>experimental feature native GUIDs</summary>
    [NativeTypeName("const void *")]
    public void* features;

    [NativeTypeName("uint32_t")]
    public uint featureNum;

    /// <summary>native configuration data passed unchanged, not an array of pointers</summary>
    [NativeTypeName("const void *")]
    public void* configurationData;

    /// <summary>"featureNum" native configuration sizes in bytes</summary>
    [NativeTypeName("const uint32_t *")]
    public uint* configurationSizes;
}
