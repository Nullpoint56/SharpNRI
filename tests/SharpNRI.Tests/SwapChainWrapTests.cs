// A swap chain's native object (GetSwapChainNativeObject) and a swap chain wrapped from one
// (WrapperVK.CreateSwapChainVK, WrapperD3D12.CreateSwapChainD3D12). The native swap chain to wrap is
// the one NRI created for a first swap chain: the wrapper must see the same native object and the
// same images, present through it, and leave it alive when disposed, since NRI does not own what it
// wraps. Each backend runs in a child process (SHARPNRI_TEST_CHILD; the module initializer below runs
// the case and exits before xunit starts): presenting from Vulkan in the test process makes later
// D3D12CreateDevice calls fail (AGENTS.md: Extensions).

using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;

namespace SharpNRI.Tests;

public sealed partial class SwapChainWrapTests(ITestOutputHelper output)
{
    private const string ChildVariable = "SHARPNRI_TEST_CHILD";
    private const string ChildPrefix = "swapchain-wrap-";
    private const int FrameNum = 3;

    /// <summary>
    /// <see cref="NriSwapChain.GetNativeObject"/> is the <c>VkSwapchainKHR</c> / <c>IDXGISwapChain*</c>;
    /// a swap chain wrapped from it has that native object and the same images (by native object),
    /// presents, and once disposed leaves the original presenting.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_wrapped_native_swap_chain_shares_its_images_presents_and_is_not_destroyed_by_the_wrapper(Backend backend)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the test window is a Win32 window; no other window system here");
        TestDevice.RequireAvailable(backend);

        var lines = RunChild(backend.Api);
        var skip = lines.FirstOrDefault(l => l.StartsWith("SKIP ", StringComparison.Ordinal));
        Assert.SkipWhen(skip is not null, skip?[5..] ?? "");
        foreach (var line in lines.Where(l => l.StartsWith("RESULT ", StringComparison.Ordinal))) GpuWork.Record(line);

        var errors = lines.Where(l => l.StartsWith("MESSAGE ", StringComparison.Ordinal)).ToList();
        Assert.True(errors.Count == 0, "NRI or the validation layer reported errors: " + string.Join(" | ", errors));
        Assert.Contains("CHECK native object is set", lines);
        Assert.Contains("CHECK the wrapper returns the native object it wraps", lines);
        Assert.Contains("CHECK the wrapper has the same images", lines);
        Assert.Contains($"CHECK {FrameNum} frames presented through the wrapper", lines);
        Assert.Contains($"CHECK {FrameNum} frames presented through the original after the wrapper was disposed", lines);
        var timing = Assert.Single(lines, l => l.StartsWith("TIMING ", StringComparison.Ordinal));
        if (timing != "TIMING feature off")
            Assert.StartsWith(backend.Api == GraphicsAPI.VK ? "TIMING unsupported" : "TIMING answered ", timing, StringComparison.Ordinal);
    }

    private string[] RunChild(GraphicsAPI api)
    {
        var self = Environment.ProcessPath!;
        var start = new ProcessStartInfo(self) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location); // "dotnet SharpNRI.Tests.dll"
        start.Environment[ChildVariable] = ChildPrefix + api;

        using var child = Process.Start(start)!;
        var stderr = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        if (!child.WaitForExit(GpuWork.GpuTimeout))
        {
            child.Kill(entireProcessTree: true);
            Assert.Fail($"the {ChildPrefix}{api} child did not finish within {GpuWork.GpuTimeout}");
        }
        child.WaitForExit();
        var lines = stdout.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines) output.WriteLine(line);
        if (stderr.Result.Length != 0) output.WriteLine("stderr: " + stderr.Result);
        Assert.True(child.ExitCode == 0, $"the {ChildPrefix}{api} child exited with {child.ExitCode}: " + string.Join(" | ", lines.Where(l => l.StartsWith("FAIL ", StringComparison.Ordinal))));
        return lines;
    }

    [ModuleInitializer]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2255", Justification = "the child mode must run before xunit's entry point")]
    internal static void RunChildIfAsked()
    {
        var name = Environment.GetEnvironmentVariable(ChildVariable);
        if (name is null || !name.StartsWith(ChildPrefix, StringComparison.Ordinal)) return;
        int code;
        try
        {
            code = Child(Enum.Parse<GraphicsAPI>(name[ChildPrefix.Length..]));
        }
        catch (Exception e)
        {
            Console.WriteLine("FAIL " + e.ToString().ReplaceLineEndings(" / "));
            code = 1;
        }
        Console.Out.Flush();
        Environment.Exit(code);
    }

    private static int Child(GraphicsAPI api)
    {
        if (NriTestDevice.Unavailable(api) is { } unavailable)
        {
            Console.WriteLine("SKIP " + unavailable);
            return 0;
        }

        using var fixture = NriTestDevice.Create(api);
        var device = fixture.Device;
        if (device.Desc.features.swapChain == 0)
        {
            Console.WriteLine($"SKIP {api}: features.swapChain is false");
            return 0;
        }

        var hwnd = CreateWindowExW(0, "STATIC", "SharpNRI swap chain wrap", WS_POPUP, 0, 0, 64, 64, 0, 0, 0, 0);
        if (hwnd == 0)
        {
            Console.WriteLine($"SKIP no desktop to create a window on (CreateWindowEx error {Marshal.GetLastPInvokeError()})");
            return 0;
        }
        try
        {
            Run(device, hwnd);
        }
        finally
        {
            DestroyWindow(hwnd);
        }

        foreach (var m in fixture.Messages.Where(m => m.IsError))
            Console.WriteLine($"MESSAGE {m.Type} {m.Text}");
        return 0;
    }

    private static void Run(NriDevice device, nint hwnd)
    {
        var ext = device.SwapChain;
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var original = ext.CreateSwapChain(new NriSwapChainDesc
        {
            Window = new NriWindow { Windows = new NriWindowsWindow(Hwnd: hwnd) },
            Queue = queue,
            Width = 64,
            Height = 64,
            TextureNum = 2,
            Format = SwapChainFormat.BT709_G22_8BIT,
            Flags = SwapChainBits.VSYNC,
        });
        var native = original.GetNativeObject();
        if (native != 0) Console.WriteLine("CHECK native object is set");

        ulong presentId = 0;
        var wrapped = device.GraphicsApi == GraphicsAPI.VK
            ? device.WrapperVK.CreateSwapChainVK(native, queue, (int)Nri.ConvertNRIFormatToVK(original.Textures[0].Desc.format), VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT,
                original.Textures[0].Desc.width, original.Textures[0].Desc.height, SwapChainBits.VSYNC | SwapChainBits.PRESENT_TIMING, hwnd: hwnd)
            : device.WrapperD3D12.CreateSwapChainD3D12((nint)native, queue, SwapChainBits.VSYNC | SwapChainBits.PRESENT_TIMING);
        using (wrapped)
        {
            if (wrapped.GetNativeObject() == native) Console.WriteLine("CHECK the wrapper returns the native object it wraps");
            var originalImages = original.Textures.Select(t => t.GetNativeObject()).ToList();
            var wrappedImages = wrapped.Textures.Select(t => t.GetNativeObject()).ToList();
            Console.WriteLine($"RESULT {device.GraphicsApi}: original {originalImages.Count} images, wrapper {wrappedImages.Count}");
            if (originalImages.Count > 0 && originalImages.SequenceEqual(wrappedImages)) Console.WriteLine("CHECK the wrapper has the same images");

            Present(device, wrapped, ref presentId);
            Console.WriteLine($"CHECK {FrameNum} frames presented through the wrapper");

            // PRESENT_TIMING on a wrapped swap chain: Vulkan drops it (NRI set up no timing queue on a
            // swap chain it did not create), DXGI's frame statistics belong to every swap chain. Without
            // features.presentTiming (lavapipe) NRI validation refuses the call whatever the backend.
            if (device.Desc.features.presentTiming == 0)
                Console.WriteLine("TIMING feature off");
            else
            {
                try
                {
                    Console.WriteLine($"TIMING answered {ext.GetPresentTimings(wrapped, new PresentTiming[4])}");
                }
                catch (NriUnsupportedException)
                {
                    Console.WriteLine("TIMING unsupported");
                }
            }
        }

        Present(device, original, ref presentId);
        Console.WriteLine($"CHECK {FrameNum} frames presented through the original after the wrapper was disposed");
    }

    private static void Present(NriDevice device, NriSwapChain swapChain, ref ulong presentId)
    {
        var ext = device.SwapChain;
        var queue = swapChain.Queue;
        var textures = swapChain.Textures;
        var acquire = textures.Select(_ => device.CreateFence(NriSwapChainExtension.SwapChainSemaphore)).ToArray();
        var release = textures.Select(_ => device.CreateFence(NriSwapChainExtension.SwapChainSemaphore)).ToArray();
        using var fence = device.CreateFence();
        using var allocator = queue.CreateCommandAllocator();
        using var commandBuffer = allocator.CreateCommandBuffer();
        try
        {
            var present = new AccessLayoutStage { access = AccessBits.NONE, layout = Layout.PRESENT, stages = StageBits.NONE };
            for (var frame = 0; frame < FrameNum; frame++)
            {
                var acquired = acquire[frame % acquire.Length];
                if (ext.AcquireNextTexture(swapChain, acquired, out var index) != NriSwapChainStatus.Ok) throw new InvalidOperationException("acquire: OUT_OF_DATE");
                allocator.Reset();
                commandBuffer.Begin();
                commandBuffer.Barrier(new NriTextureBarrier(textures[(int)index], GpuWork.Undefined, present));
                commandBuffer.End();
                queue.Submit([commandBuffer], [new NriFenceSubmit(acquired, 0, StageBits.ALL)], [new NriFenceSubmit(release[index], 0), new NriFenceSubmit(fence, (ulong)frame + 1)]);
                if (ext.QueuePresent(swapChain, release[index], ++presentId) != NriSwapChainStatus.Ok) throw new InvalidOperationException("present: OUT_OF_DATE");
                GpuWork.Wait(fence, (ulong)frame + 1);
            }
            device.WaitIdle();
        }
        finally
        {
            foreach (var f in acquire) f.Dispose();
            foreach (var f in release) f.Dispose();
        }
    }

    private const uint WS_POPUP = 0x80000000; // never shown
    private const uint VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT = 0x00000010;

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);
}
