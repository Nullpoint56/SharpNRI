// The Agility SDK, loaded from a path (NriDeviceOptions.D3D12AgilitySdkPath): the staged D3D12Core.dll
// beside the assembly is the runtime. The oracle is the file the device's code is in (D3D12Runtime),
// plus the absence of NRI's OPTIONS22 warning, which only the inbox runtime gives.
//
// On this machine Windows Developer Mode is on, so these tests cannot show that the device factory
// route needs no Developer Mode; the Windows CI runner, which has it off, is the test of that.

using SharpNRI.Native;
using Xunit;

namespace SharpNRI.Tests;

public sealed class AgilityTests
{
    [Fact]
    public void The_staged_Agility_SDK_is_found_beside_the_assembly()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "D3D12 is Windows only");
        var path = NriDevice.DefaultAgilitySdkPath;
        Assert.NotNull(path);
        Assert.True(File.Exists(Path.Combine(path!, "D3D12Core.dll")));
        Assert.True(File.Exists(Path.Combine(path!, "d3d12SDKLayers.dll")));
    }

    [Fact]
    public void A_D3D12_device_uses_the_Agility_SDK_by_default()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(GraphicsAPI.D3D12, messages);

        Assert.Equal(NriDevice.DefaultAgilitySdkPath!.TrimEnd(Path.DirectorySeparatorChar), D3D12Runtime.DirectoryOf(device), ignoreCase: true);
        Assert.DoesNotContain(messages, m => m.Text.Contains("options22", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    private static NriDevice CreateWith(NriD3D12ExperimentalFeature feature, List<NriMessage> messages) => NriDevice.Create(new NriDeviceOptions
    {
        GraphicsApi = GraphicsAPI.D3D12,
        Adapter = TestDevice.AdapterFor(GraphicsAPI.D3D12),
        EnableNriValidation = true,
        EnableGraphicsApiValidation = true,
        D3D12ExperimentalFeatures = [feature],
        MessageHandler = (in NriMessage m) => { lock (messages) messages.Add(m); },
    });

    /// <summary>
    /// An experimental feature the runtime does not know is never dropped: creation throws, naming the
    /// feature, after NRI's warning with the runtime's code.
    /// </summary>
    [Fact]
    public void An_experimental_feature_the_runtime_refuses_fails_the_creation()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        var messages = new List<NriMessage>();
        var unknown = new Guid("5a9c2f0e-6a1b-4a57-9d55-0f6e2b7c1d11");
        var refused = Assert.Throws<NriUnsupportedException>(() => CreateWith(new NriD3D12ExperimentalFeature(unknown, new byte[] { 1, 2, 3, 4 }), messages));
        GpuWork.Record(refused.Message);
        Assert.Contains(unknown.ToString(), refused.Message, StringComparison.Ordinal);
        Assert.Contains(messages, m => m.Type == Message.WARNING && m.Text.Contains("experimental features could not be enabled", StringComparison.Ordinal));
    }

    /// <summary>A known one, <c>D3D12GPUUploadHeapsOnUnsupportedOS</c>, is on in the device it was asked for, where the runtime takes it (Developer Mode; a retail Agility SDK refuses <c>D3D12ExperimentalShaderModels</c> even so).</summary>
    [Fact]
    public void A_known_experimental_feature_gives_a_device()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        var messages = new List<NriMessage>();
        NriDevice device;
        try
        {
            device = CreateWith(new NriD3D12ExperimentalFeature(new Guid("45dc51f3-767f-4588-b206-0baa2b16fbae")), messages);
        }
        catch (NriUnsupportedException e)
        {
            Assert.Skip($"the runtime refused D3D12GPUUploadHeapsOnUnsupportedOS (Windows' Developer Mode is off?): {messages.LastOrDefault(m => m.Text.Contains("experimental", StringComparison.Ordinal)).Text ?? e.Message}");
            return;
        }
        using (device)
        {
            System.Runtime.InteropServices.Marshal.AddRef(device.GetNativeObject()); // released by the Vortice wrapper's Dispose
            using var d3d = new Vortice.Direct3D12.ID3D12Device(device.GetNativeObject());
            using var configuration = d3d.QueryInterface<Vortice.Direct3D12.ID3D12DeviceConfiguration>();
            Assert.Equal(1u, configuration.Description.NumEnabledExperimentalFeatures);
        }
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// An empty path asks for no SDK of NRI's, so the device takes the process's own selection: the inbox
    /// runtime, unless something selected the Agility SDK for the process. Enumerating adapters does
    /// (<c>nriSetD3D12AgilitySdkPath</c>), and this suite enumerated them before any test ran, so here it
    /// is the Agility SDK; InboxRuntimeTests has the other half in a process of its own.
    /// </summary>
    [Fact]
    public void An_empty_path_leaves_the_runtime_to_the_process()
    {
        TestDevice.RequireAvailable(new Backend(GraphicsAPI.D3D12));
        var messages = new List<NriMessage>();
        using var device = NriDevice.Create(new NriDeviceOptions
        {
            GraphicsApi = GraphicsAPI.D3D12,
            Adapter = TestDevice.AdapterFor(GraphicsAPI.D3D12),
            D3D12AgilitySdkPath = "",
            MessageHandler = (in NriMessage m) => messages.Add(m),
        });

        Assert.Equal(NriDevice.DefaultAgilitySdkPath!.TrimEnd(Path.DirectorySeparatorChar), D3D12Runtime.DirectoryOf(device), ignoreCase: true);
        Assert.DoesNotContain(messages, m => m.IsError);
    }
}
