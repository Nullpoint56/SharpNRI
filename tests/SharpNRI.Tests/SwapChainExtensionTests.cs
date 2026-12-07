// The SwapChain and LowLatency extensions. No test can create a window in CI, so on the GPU
// backends only acquisition is checked (against features.swapChain and features.lowLatency), with
// NONE's answer recorded alongside as part of the availability table. The NONE backend creates a
// swap chain for any non-null window handle, which is used for one thing it can measure: the
// lifetime of the swap chain's non-owning textures and the disposal order. NONE is not validated
// (AGENTS.md: Extensions), so nothing there says the calls themselves are legal.

using System.Runtime.InteropServices;
using SharpNRI.Native;
using Xunit;

namespace SharpNRI.Tests;

public sealed partial class SwapChainExtensionTests
{
    [Theory]
    [MemberData(nameof(TestDevice.AllBackends), MemberType = typeof(TestDevice))]
    public void SwapChain_acquisition_follows_features_swapChain(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);

        var expected = backend.Api == GraphicsAPI.NONE || device.Desc.features.swapChain != 0;
        GpuWork.Record($"{backend}: features.swapChain={device.Desc.features.swapChain}, acquired={device.TrySwapChain is not null}");
        Assert.Equal(expected, device.TrySwapChain is not null);
        if (expected) Assert.Same(device.SwapChain, device.TrySwapChain);
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    [Theory]
    [MemberData(nameof(TestDevice.AllBackends), MemberType = typeof(TestDevice))]
    public void LowLatency_acquisition_follows_features_lowLatency(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);

        var acquired = device.TryLowLatency is not null;
        GpuWork.Record($"{backend}: features.lowLatency={device.Desc.features.lowLatency}, acquired={acquired}");
        Assert.Equal(device.Desc.features.lowLatency != 0, acquired);
        if (!acquired) Assert.Throws<NriUnsupportedException>(() => device.LowLatency);
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// Object lifetime, which is what NONE is for: the swap chain's textures are not the caller's,
    /// are not counted as children, and die with the swap chain. The frame in the middle only puts
    /// the textures through acquire and present; NONE validates none of it.
    /// </summary>
    [Fact]
    public void A_swap_chain_on_NONE_runs_a_frame_and_owns_its_textures()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "NRI reads the Windows member of Window only on Windows");
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(GraphicsAPI.NONE, messages);
        var ext = device.SwapChain;
        var queue = device.GetQueue(QueueType.GRAPHICS);

        using var acquire = device.CreateFence(NriSwapChainExtension.SwapChainSemaphore);
        using var release = device.CreateFence(NriSwapChainExtension.SwapChainSemaphore);

        IReadOnlyList<NriTexture> textures;
        using (var swapChain = ext.CreateSwapChain(new NriSwapChainDesc
        {
            Window = new NriWindow { Windows = new NriWindowsWindow(Hwnd: 0x1234) }, // NONE never touches it
            Queue = queue,
            Width = 64,
            Height = 64,
            TextureNum = 2,
            Format = SwapChainFormat.BT709_G22_8BIT,
            Flags = SwapChainBits.VSYNC | SwapChainBits.WAITABLE | SwapChainBits.PRESENT_TIMING,
        }))
        {
            Assert.Same(queue, swapChain.Queue);
            textures = ext.GetSwapChainTextures(swapChain);
            Assert.NotEmpty(textures);
            Assert.Same(swapChain.Textures, textures);
            Assert.All(textures, t => Assert.False(t.IsOwned));
            Assert.Equal(3, device.LiveObjects); // two fences and the swap chain; its textures are not children

            textures[0].Dispose(); // a no-op: the swap chain owns it
            Assert.Equal(3, device.LiveObjects);

            Assert.Equal(NriSwapChainStatus.Ok, ext.AcquireNextTexture(swapChain, acquire, out var index));
            Assert.InRange(index, 0u, (uint)textures.Count - 1);
            Assert.Equal(NriSwapChainStatus.Ok, ext.QueuePresent(swapChain, release, presentId: 1));
            ext.WaitForPresent(swapChain, 1);
            Assert.Equal(0, ext.GetPresentTimings(swapChain, new PresentTiming[4])); // NONE presents nothing anywhere
            _ = ext.GetDisplayDesc(swapChain);
        }

        // The swap chain's textures went with it; their handles, like NRI pointers, are not told (IsDisposed reports only caller-owned objects).
        Assert.Equal(2, device.LiveObjects);
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>
    /// <see cref="NriSwapChainDesc.HdrMetadata"/> reaches NRI: its validation refuses a chromaticity
    /// outside [0, 1] with <c>INVALID_ARGUMENT</c> and names the field, and accepts HDR10 values (on
    /// Windows NRI then ignores them: <c>VK_EXT_hdr_metadata</c> is applied outside Windows only).
    /// D3D12, on a hidden window: creating a swap chain presents nothing.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void HDR_metadata_reaches_NRI_validation(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the test window is a Win32 window; no other window system here");
        Assert.SkipWhen(backend.Api == GraphicsAPI.VK, "VK: a Vulkan swap chain stays out of the test process (presenting from Vulkan poisons later D3D12 devices, AGENTS.md: Extensions); NRI's validation of the metadata is the same on every backend");
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        Assert.SkipWhen(device.Desc.features.swapChain == 0, $"{backend}: features.swapChain is false");

        var hwnd = CreateWindowExW(0, "STATIC", "SharpNRI HDR metadata", WS_POPUP, 0, 0, 64, 64, 0, 0, 0, 0);
        Assert.SkipWhen(hwnd == 0, $"no desktop to create a window on (CreateWindowEx error {Marshal.GetLastPInvokeError()})");
        try
        {
            var hdr10 = new HdrMetadata
            {
                redPrimary = new ChromaticityCoords { x = 0.708f, y = 0.292f },
                greenPrimary = new ChromaticityCoords { x = 0.170f, y = 0.797f },
                bluePrimary = new ChromaticityCoords { x = 0.131f, y = 0.046f },
                whitePoint = new ChromaticityCoords { x = 0.3127f, y = 0.3290f },
                minLuminance = 0.0001f,
                maxLuminance = 1000,
                maxContentLightLevel = 1000,
                maxFrameAverageLightLevel = 400,
            };
            NriSwapChainDesc Desc(HdrMetadata metadata) => new()
            {
                Window = new NriWindow { Windows = new NriWindowsWindow(Hwnd: hwnd) },
                Queue = device.GetQueue(QueueType.GRAPHICS),
                Width = 64,
                Height = 64,
                TextureNum = 2,
                Format = SwapChainFormat.BT2020_G2084_10BIT,
                HdrMetadata = metadata,
            };

            var refused = Assert.ThrowsAny<NriException>(() => device.SwapChain.CreateSwapChain(Desc(hdr10 with { redPrimary = new ChromaticityCoords { x = 2, y = 0.292f } })).Dispose());
            Assert.Equal(Result.INVALID_ARGUMENT, refused.Result);
            Assert.Contains("'hdrMetadata.redPrimary' must be in [0; 1]", refused.Message, StringComparison.Ordinal);

            using var swapChain = device.SwapChain.CreateSwapChain(Desc(hdr10));
            Assert.NotEmpty(swapChain.Textures);
        }
        finally
        {
            DestroyWindow(hwnd);
        }
        Assert.Single(messages, m => m.IsError); // the refused metadata's report, nothing else
    }

    private const uint WS_POPUP = 0x80000000; // never shown

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);
}
