namespace SharpNRI.Native;

/// <summary>D3D12: with AgilitySDK support, creation prefers "independent devices", which affects validation, GBV, DRED, experimental features and AgilitySDK selection. On failure, NRI allows singleton reuse, then falls back to global configuration; requested settings may not be honored</summary>
public unsafe partial struct DeviceCreationDesc
{
    [NativeTypeName("nri::GraphicsAPI")]
    public GraphicsAPI graphicsAPI;

    [NativeTypeName("nri::Robustness")]
    public Robustness robustness;

    [NativeTypeName("nri::DeviceLostInfoLevel")]
    public DeviceLostInfoLevel deviceLostInfoLevel;

    [NativeTypeName("const AdapterDesc *")]
    public AdapterDesc* adapterDesc;

    [NativeTypeName("nri::CallbackInterface")]
    public CallbackInterface callbackInterface;

    [NativeTypeName("nri::AllocationCallbacks")]
    public AllocationCallbacks allocationCallbacks;

    /// <summary>One "GRAPHICS" queue is created by default</summary>
    [NativeTypeName("const QueueFamilyDesc *")]
    public QueueFamilyDesc* queueFamilies;

    /// <summary>put "GRAPHICS" queue at the beginning of the list</summary>
    [NativeTypeName("uint32_t")]
    public uint queueFamilyNum;

    /// <summary>D3D specific (independent D3D12 devices do not enable AMD shader extensions) AgilitySDK only; requests cannot be silently dropped</summary>
    [NativeTypeName("nri::D3D12ExperimentalFeaturesDesc")]
    public D3D12ExperimentalFeaturesDesc d3d12ExperimentalFeatures;

    /// <summary>vendor specific shader extensions (default is "NRI_SHADER_EXT_REGISTER", space is always "0")</summary>
    [NativeTypeName("uint32_t")]
    public uint d3dShaderExtRegister;

    /// <summary>no "memset" functionality in D3D, "CmdZeroBuffer" implemented via a bunch of copies (4 Mb by default)</summary>
    [NativeTypeName("uint32_t")]
    public uint d3dZeroBufferSize;

    /// <summary>AgilitySDK directory override; "NULL" keeps the current runtime selection</summary>
    [NativeTypeName("const char *")]
    public sbyte* d3d12AgilitySdkPath;

    /// <summary>Vulkan specific</summary>
    [NativeTypeName("nri::VKBindingOffsets")]
    public VKBindingOffsets vkBindingOffsets;

    /// <summary>to enable</summary>
    [NativeTypeName("nri::VKExtensions")]
    public VKExtensions vkExtensions;

    /// <summary>appended to "VkInstanceCreateInfo::pNext"</summary>
    [NativeTypeName("const void *")]
    public void* vkInstanceCreateInfoNext;

    /// <summary>Switches (disabled by default) embedded validation layer, checks for NRI specifics</summary>
    [NativeTypeName("bool")]
    public byte enableNRIValidation;

    /// <summary>GAPI-provided validation layer (METAL: ignored, set "MTL_DEBUG_LAYER=1" instead)</summary>
    [NativeTypeName("bool")]
    public byte enableGraphicsAPIValidation;

    /// <summary>enable? but why? (auto-enabled if deferred contexts are not supported)</summary>
    [NativeTypeName("bool")]
    public byte enableD3D11CommandBufferEmulation;

    /// <summary>slow but useful, can only be enabled if envvar "NV_ALLOW_RAYTRACING_VALIDATION" is set to "1"</summary>
    [NativeTypeName("bool")]
    public byte enableD3D12RayTracingValidation;

    /// <summary>D3D12: very slow GPU-based validation (expects "enableGraphicsAPIValidation")</summary>
    [NativeTypeName("bool")]
    public byte enableD3D12GpuBasedValidation;

    /// <summary>VK: check GPU synchronization hazards (expects "enableGraphicsAPIValidation")</summary>
    [NativeTypeName("bool")]
    public byte enableVKSynchronizationValidation;

    /// <summary>VK: memory is not cleared by default; page clears are fast</summary>
    [NativeTypeName("bool")]
    public byte enableMemoryZeroInitialization;

    /// <summary>Switches (enabled by default) to save CPU memory in some implementations</summary>
    [NativeTypeName("bool")]
    public byte disableVKRayTracing;

    /// <summary>even if AgilitySDK is in use, some apps still use legacy barriers. It can be important for integrations</summary>
    [NativeTypeName("bool")]
    public byte disableD3D12EnhancedBarriers;

    /// <summary>D3D12: don't "SetBreakOnSeverity" for "ERROR" and "CORRUPTION" (messages still go through "CallbackInterface", if supported)</summary>
    [NativeTypeName("bool")]
    public byte disableD3D12BreakOnError;
}
