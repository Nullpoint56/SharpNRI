// L2 — what a device is created with.
//
// A managed mirror of DeviceCreationDesc, field for field, so that nothing that needs pinning
// (queue families, extension name arrays, the adapter desc, the callback structs) has to be
// pinned by the caller. The names are NRI's; the defaults are NRI's.

using SharpNRI.Native;

namespace SharpNRI;

/// <summary>One family of queues to create: a type and how many.</summary>
/// <param name="Type">Graphics, compute, copy, video decode or encode.</param>
/// <param name="Count">How many. Must not exceed <see cref="NriAdapter.QueueCount"/>.</param>
/// <param name="Priorities">
/// Optional, one per queue, in [-1, 1]: low below 0, normal 0, high above 0.
/// </param>
public readonly record struct NriQueueFamily(QueueType Type, uint Count = 1, float[]? Priorities = null);

/// <summary>One D3D12 experimental feature: its GUID (<c>d3d12.h</c>, for example <c>D3D12GPUUploadHeapsOnUnsupportedOS</c>) and the configuration structure it takes, if any.</summary>
public readonly record struct NriD3D12ExperimentalFeature(Guid Feature, ReadOnlyMemory<byte> Configuration = default);

/// <summary>Options for <see cref="NriDevice.Create"/>. Property names follow <c>DeviceCreationDesc</c>.</summary>
public sealed class NriDeviceOptions
{
    /// <summary>Exactly one backend bit: <c>VK</c>, <c>D3D12</c> or <c>NONE</c>.</summary>
    public required GraphicsAPI GraphicsApi { get; init; }

    /// <summary>
    /// The adapter to create on; NRI picks when null: the first adapter of its own enumeration that
    /// supports <see cref="GraphicsApi"/>. For Vulkan that enumeration runs the Vulkan pass only, so creating a Vulkan device loads no D3D12 runtime; for D3D12 it is the full
    /// enumeration (<see cref="NriAdapter.Enumerate()"/>), as before, so the desc stays the one NRI gave.
    /// </summary>
    public NriAdapter? Adapter { get; init; }

    public Robustness Robustness { get; init; }

    /// <summary>What a lost device can tell (<see cref="NriDevice.ReportDeviceLostInfo"/>). D3D12: DRED, this device's own setting on the Agility SDK; see <see cref="EnableGraphicsApiValidation"/>.</summary>
    public DeviceLostInfoLevel DeviceLostInfoLevel { get; init; }

    /// <summary>
    /// Queue families to create. One graphics queue when empty, which is NRI's default. Put the
    /// graphics family first. Requesting compute or copy queues switches Vulkan resources created
    /// without <c>queueExclusive</c> to concurrent sharing; see the guide.
    /// </summary>
    public IReadOnlyList<NriQueueFamily> QueueFamilies { get; init; } = [];

    /// <summary>Receives every message NRI produces. The device records the last error regardless.</summary>
    public NriMessageHandler? MessageHandler { get; init; }

    /// <summary>
    /// Break into an attached debugger after an error message. No-op without one. Also governs the
    /// D3D12 debug layer's own break (<c>ID3D12InfoQueue::SetBreakOnSeverity</c> for ERROR and
    /// CORRUPTION, which NRI sets whenever <see cref="EnableGraphicsApiValidation"/> is on): NRI
    /// sets it only when this is true and a debugger is attached when the device is created
    /// (<c>disableD3D12BreakOnError</c>). Otherwise a D3D12 debug-layer error arrives
    /// as an error message (<c>[id] text</c>) instead of a <c>DebugBreak</c> that surfaces as an SEH
    /// exception out of the NRI call, or kills a process with no debugger.
    /// </summary>
    public bool BreakOnError { get; init; }

    /// <summary>Host allocator for NRI's bookkeeping. NRI's own when null.</summary>
    public INriAllocator? Allocator { get; init; }

    /// <summary>
    /// Also route VMA and D3D12MA host allocations through <see cref="Allocator"/>. Off by
    /// default: those allocators are chatty and the usual reason to supply one is accounting
    /// NRI's own use. Maps to the inverse of <c>disable3rdPartyAllocationCallbacks</c>.
    /// </summary>
    public bool ForwardAllocatorToThirdParty { get; init; }

    /// <summary>D3D: register for vendor shader extensions, space 0. NRI's default when 0.</summary>
    public uint D3DShaderExtRegister { get; init; }

    /// <summary>D3D: scratch size for <c>CmdZeroBuffer</c> emulation. 4 MB when 0.</summary>
    public uint D3DZeroBufferSize { get; init; }

    /// <summary>
    /// D3D12: experimental features to enable before the device is created
    /// (<c>ID3D12DeviceFactory::EnableExperimentalFeatures</c>, <c>d3d12ExperimentalFeatures</c>). Needs the
    /// Agility SDK, and usually Windows' Developer Mode. Never dropped silently: when they cannot be
    /// enabled, creation throws <see cref="NriUnsupportedException"/>. A call to
    /// <c>D3D12EnableExperimentalFeatures</c> by the application does not reach a device NRI creates on
    /// the Agility SDK; this option does.
    /// </summary>
    public IReadOnlyList<NriD3D12ExperimentalFeature> D3D12ExperimentalFeatures { get; init; } = [];

    /// <summary>
    /// D3D12: the directory holding the Agility SDK's <c>D3D12Core.dll</c>. Null means the
    /// <c>AgilitySDK</c> directory beside the SharpNRI assembly when it exists (the native package
    /// stages it there), otherwise the inbox runtime. An empty string forces the inbox runtime.
    /// A managed host cannot export <c>D3D12SDKVersion</c>, so this is the only way the SDK loads;
    /// see AGENTS.md: D3D12 and the Agility SDK.
    /// </summary>
    public string? D3D12AgilitySdkPath { get; init; }

    /// <summary>
    /// Vulkan: the per-register-class binding shifts applied to every descriptor range. All zero
    /// means the shader's binding is the register index. Must match what the shader compiler was
    /// given.
    /// </summary>
    public VKBindingOffsets VkBindingOffsets { get; init; }

    public IReadOnlyList<string> VkInstanceExtensions { get; init; } = [];
    public IReadOnlyList<string> VkDeviceExtensions { get; init; } = [];

    /// <summary>
    /// Vulkan: the head of a <c>pNext</c> chain of Vulkan structures that NRI appends to
    /// <c>VkInstanceCreateInfo::pNext</c> when it creates the instance
    /// (<c>vkInstanceCreateInfoNext</c>), after its own
    /// <c>VkDebugUtilsMessengerCreateInfoEXT</c> and, with <see cref="EnableGraphicsApiValidation"/>,
    /// <c>VkValidationFeaturesEXT</c>, which the chain must not repeat. The usual one is
    /// <c>VkLayerSettingsCreateInfoEXT</c> (<c>VK_EXT_layer_settings</c>): validation-layer settings
    /// for this device's instance only, where the layer's environment variables apply to the whole
    /// process and are not seen on Linux or macOS when set from .NET. The caller owns the memory,
    /// which must stay valid until <see cref="NriDevice.Create"/> returns. Zero for none. Ignored by
    /// the other backends and by <see cref="NriDevice.CreateFromVulkan"/>, whose instance is the
    /// caller's.
    /// </summary>
    public nint VkInstanceCreateInfoNext { get; init; }

    /// <summary>NRI's embedded validation. Checks NRI's own rules, both backends.</summary>
    public bool EnableNriValidation { get; init; }

    /// <summary>
    /// The backend's validation: Vulkan validation layers or the D3D12 debug layer. D3D12: on the Agility
    /// SDK each device is independent and has its own setting. Where NRI cannot create such a device (the
    /// inbox runtime of an older Windows) it is one setting per process, which NRI says in a warning: asking
    /// for it while a D3D12 device without it is alive then removes that device
    /// (<c>DXGI_ERROR_DEVICE_RESET</c>).
    /// </summary>
    public bool EnableGraphicsApiValidation { get; init; }

    /// <summary>
    /// Vulkan: the validation layer's synchronization checks too (<c>SYNC-HAZARD-*</c>), which find missing
    /// barriers. Slower. Needs <see cref="EnableGraphicsApiValidation"/>; ignored without it.
    /// </summary>
    public bool EnableVkSynchronizationValidation { get; init; }

    /// <summary>D3D12 only, slow, and needs <c>NV_ALLOW_RAYTRACING_VALIDATION=1</c> in the environment.</summary>
    public bool EnableD3D12RayTracingValidation { get; init; }

    /// <summary>
    /// D3D12: GPU-based validation (<c>ID3D12Debug1::SetEnableGPUBasedValidation</c>),
    /// which checks descriptors and resource states while shaders execute. Slow. Needs
    /// <see cref="EnableGraphicsApiValidation"/>; ignored without it. This device's own setting on the
    /// Agility SDK; elsewhere it is process-global like the debug layer (see there), and every D3D12
    /// device created later runs with it.
    /// </summary>
    public bool EnableD3D12GpuBasedValidation { get; init; }

    /// <summary>Clear memory on allocation. Off by default on both backends.</summary>
    public bool EnableMemoryZeroInitialization { get; init; }

    /// <summary>Vulkan: skip ray-tracing extensions to save host memory.</summary>
    public bool DisableVkRayTracing { get; init; }

    /// <summary>D3D12: use legacy barriers even with the Agility SDK present.</summary>
    public bool DisableD3D12EnhancedBarriers { get; init; }
}
