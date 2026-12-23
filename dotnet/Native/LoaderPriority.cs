namespace SharpNRI.Native;

/// <summary>Priority between loaders (D3D11, VK, WGPU: ignored, "WARNING" is reported if not "NORMAL")</summary>
[NativeTypeName("uint8_t")]
public enum LoaderPriority : byte
{
    NORMAL,
    LOW,
    HIGH,
    REALTIME,
    MAX_NUM,
}
