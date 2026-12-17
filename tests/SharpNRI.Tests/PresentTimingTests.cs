// PRESENT_TIMING (patch 0051): when tracked presentations reach the display. A visible Win32
// window, a VSYNC swap chain, FrameNum presents each with a presentId, GetPresentTimings after
// every present and for a while after the last. Each backend runs in a child process (this test
// executable started again with SHARPNRI_TEST_CHILD set; the module initializer below runs the
// frames and exits before xunit starts): presenting from Vulkan in the test process makes later
// D3D12CreateDevice calls fail with DXGI_ERROR_DEVICE_RESET (AGENTS.md: Extensions).
//
// What is asserted is what the call promises: ids strictly increase and name presents made; every
// displayTime lies between Stopwatch readings taken before the first present and after the last
// read, so it is in Stopwatch ticks; the refresh cycle is known; consecutive displayed presentations
// are a whole number of refresh cycles apart.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;

namespace SharpNRI.Tests;

public sealed partial class PresentTimingTests(ITestOutputHelper output)
{
    private const string ChildVariable = "SHARPNRI_TEST_CHILD";
    private const string ChildPrefix = "present-timing-";
    private const int FrameNum = 180;

    private readonly record struct Timing(ulong PresentId, ulong DisplayTime, ulong RefreshDuration, bool IsVariableRefresh);

    /// <summary>
    /// <see cref="NriSwapChainExtension.GetPresentTimings"/> on a VSYNC swap chain with
    /// <c>PRESENT_TIMING</c>: Vulkan through <c>VK_EXT_present_timing</c> (the first-pixel-out stage,
    /// converted to the CPU clock with calibrated timestamps), D3D12 through DXGI's frame statistics
    /// (the presentation on screen at the last vblank and the QPC time of that vblank).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Tracked_presentations_report_display_times_in_Stopwatch_ticks_whole_refresh_cycles_apart(Backend backend)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the test window is a Win32 window; no other window system here");
        TestDevice.RequireAvailable(backend);

        var lines = RunChild(backend.Api);
        var skip = lines.FirstOrDefault(l => l.StartsWith("SKIP ", StringComparison.Ordinal));
        Assert.SkipWhen(skip is not null, skip?[5..] ?? "");
        foreach (var line in lines.Where(l => l.StartsWith("RESULT ", StringComparison.Ordinal))) GpuWork.Record(line);
        var errors = lines.Where(l => l.StartsWith("MESSAGE ", StringComparison.Ordinal)).ToList();
        Assert.True(errors.Count == 0, "NRI or the validation layer reported errors: " + string.Join(" | ", errors));

        var untimed = Assert.Single(lines, l => l.StartsWith("UNTIMED ", StringComparison.Ordinal));
        Assert.StartsWith("UNTIMED NriException FAILURE GetPresentTimings: FAILURE", untimed, StringComparison.Ordinal);
        Assert.Contains("Swap chain has not been created with 'PRESENT_TIMING' flag", untimed, StringComparison.Ordinal);

        var window = Assert.Single(lines, l => l.StartsWith("WINDOW ", StringComparison.Ordinal)).Split(' ');
        var (start, end) = (ulong.Parse(window[1], CultureInfo.InvariantCulture), ulong.Parse(window[2], CultureInfo.InvariantCulture));
        var timings = lines.Where(l => l.StartsWith("TIMING ", StringComparison.Ordinal)).Select(l =>
        {
            var f = l.Split(' ');
            return new Timing(ulong.Parse(f[1], CultureInfo.InvariantCulture), ulong.Parse(f[2], CultureInfo.InvariantCulture),
                ulong.Parse(f[3], CultureInfo.InvariantCulture), f[4] == "1");
        }).ToList();

        // Timing needs a display that shows the frames. Measured 2026-12-01: without a physical
        // display (the CI runner: WARP on the Basic Display adapter) and with the development
        // machine's display asleep, DXGI's frame statistics carry no vblank time (PresentCount
        // advances, SyncQPCTime and the refresh counts stay 0), so NRI reports nothing on D3D12;
        // with the display asleep NVIDIA's Vulkan driver reports every presentation with a first
        // pixel time of 0 (not shown) and a refresh cycle of 6951800 ns instead of the panel's 6062300.
        const string NoDisplay = "no presentation reached a display (asleep, locked or absent: DXGI then has no vblank time, Vulkan reports every first-pixel time as 0)";
        Assert.SkipWhen(backend.Api == GraphicsAPI.D3D12 && timings.Count == 0, $"{backend}: {NoDisplay}");
        Assert.True(timings.Count > 0, $"no timing reported for {FrameNum} tracked presents");
        for (var i = 0; i < timings.Count; i++)
        {
            Assert.InRange(timings[i].PresentId, 1UL, (ulong)FrameNum);
            if (i > 0) Assert.True(timings[i].PresentId > timings[i - 1].PresentId, $"presentId {timings[i].PresentId} follows {timings[i - 1].PresentId}");
        }

        var shown = timings.Where(t => t.DisplayTime != 0).ToList();
        Assert.SkipWhen(shown.Count == 0, $"{backend}: {NoDisplay}; {timings.Count} presentations reported");
        Assert.True(shown.Count >= FrameNum / 4, $"{shown.Count} of {timings.Count} reported presentations have a display time");
        Assert.All(shown, t => Assert.InRange(t.DisplayTime, start, end));
        for (var i = 1; i < shown.Count; i++)
            Assert.True(shown[i].DisplayTime >= shown[i - 1].DisplayTime, $"presentId {shown[i].PresentId} shown before {shown[i - 1].PresentId}");

        // The median over the settled second half: right after the display was idle the driver's cycle
        // settles for some 30 presents (6.8 to 6.06 ms, 2026-12-03), and one sample is noise (the last
        // one was 5.47 ms in that run, every other 6.06)
        Assert.All(shown.Where(t => t.RefreshDuration != 0), t => Assert.InRange(t.RefreshDuration, 1_000_000UL, 100_000_000UL));
        var settled = shown.Skip(shown.Count / 2).ToList();
        var known = settled.Select(t => t.RefreshDuration).Where(r => r != 0).Order().ToList();
        Assert.True(known.Count > 0, "the refresh cycle is unknown at the end of the run");
        var refresh = known[known.Count / 2];

        // GetDisplayRefreshInfo: the configured rate (0: unknown) is the measured cycle's, within 2%; the bounds hold it
        var rates = Assert.Single(lines, l => l.StartsWith("REFRESH ", StringComparison.Ordinal)).Split(' ');
        var (minRate, maxRate, nominal) = (float.Parse(rates[1], CultureInfo.InvariantCulture), float.Parse(rates[2], CultureInfo.InvariantCulture), float.Parse(rates[3], CultureInfo.InvariantCulture));
        GpuWork.Record($"{backend}: display refresh {minRate}-{maxRate} Hz, nominal {nominal} Hz, {rates[4]}, {rates[5]}");
        if (nominal != 0)
        {
            Assert.InRange(1e9 / nominal, refresh * 0.98, refresh * 1.02);
            if (minRate != 0) Assert.True(minRate <= nominal, $"minimum {minRate} Hz above the nominal {nominal} Hz");
            if (maxRate != 0) Assert.True(maxRate >= nominal, $"maximum {maxRate} Hz below the nominal {nominal} Hz");
        }

        // Consecutive presents, both shown: a whole number of refresh cycles apart. Not "at least
        // one": NVIDIA's Vulkan driver reported the same first-pixel time for two consecutive
        // presents (a standalone probe, windowed FIFO, 2026-12-01). How many are one cycle apart
        // depends on the load on the GPU, so it is recorded, not asserted.
        var cycles = new List<double>();
        for (var i = 1; i < settled.Count; i++)
        {
            if (settled[i].PresentId != settled[i - 1].PresentId + 1) continue;
            var ns = (settled[i].DisplayTime - settled[i - 1].DisplayTime) * 1e9 / Stopwatch.Frequency;
            cycles.Add(ns / refresh);
        }
        var list = string.Join(' ', cycles.Select(c => c.ToString("0.00", CultureInfo.InvariantCulture)));
        GpuWork.Record($"{backend}: {timings.Count} timings, {shown.Count} shown, refresh {refresh} ns, "
            + $"{cycles.Count(c => Math.Round(c) == 1)} of {cycles.Count} consecutive presents one cycle apart: {list}");
        Assert.True(cycles.Count >= FrameNum / 16, $"only {cycles.Count} pairs of consecutive presents were both shown");
        Assert.True(cycles.All(c => Math.Abs(c - Math.Round(c)) < 0.15), $"refresh cycles between consecutive presents, not all whole: {list}");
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
        var adapter = NriTestDevice.AdapterFor(api)?.Name ?? "?";
        if (device.Desc.features.swapChain == 0 || device.Desc.features.presentTiming == 0)
        {
            Console.WriteLine($"SKIP {api} on {adapter}: features.presentTiming is false (Vulkan: needs VK_EXT_present_timing with presentTiming, VK_KHR_present_id2 and a CPU time domain for calibrated timestamps)");
            return 0;
        }

        var hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, "STATIC", "SharpNRI present timing", WS_POPUP | WS_VISIBLE, 0, 0, 256, 256, 0, 0, 0, 0);
        if (hwnd == 0)
        {
            Console.WriteLine($"SKIP no desktop to create a window on (CreateWindowEx error {Marshal.GetLastPInvokeError()})");
            return 0;
        }

        var timings = new List<PresentTiming>();
        ulong start, end;
        string untimed;
        DisplayRefreshInfo refreshInfo;
        try
        {
            (start, end) = Present(device, hwnd, timings, out refreshInfo);
            untimed = Untimed(device, hwnd);
        }
        finally
        {
            DestroyWindow(hwnd);
        }

        Console.WriteLine($"RESULT {api} on {adapter}: {timings.Count} timings for {FrameNum} presents");
        Console.WriteLine($"WINDOW {start} {end}");
        Console.WriteLine($"UNTIMED {untimed}");
        Console.WriteLine(FormattableString.Invariant($"REFRESH {refreshInfo.minRefreshRate} {refreshInfo.maxRefreshRate} {refreshInfo.nominalRefreshRate} {refreshInfo.variableRefreshSupport} {refreshInfo.refreshMode}"));
        foreach (var t in timings)
            Console.WriteLine($"TIMING {t.presentId} {t.displayTime} {t.refreshDuration} {t.isVariableRefresh}");
        foreach (var m in fixture.Messages.Where(m => m.IsError && !m.Text.Contains("'PRESENT_TIMING' flag", StringComparison.Ordinal)))
            Console.WriteLine($"MESSAGE {m.Type} {m.Text}");
        return 0;
    }

    /// <summary>A swap chain created without <c>PRESENT_TIMING</c>: NRI validation refuses the call.</summary>
    private static string Untimed(NriDevice device, nint hwnd)
    {
        using var swapChain = device.SwapChain.CreateSwapChain(new NriSwapChainDesc
        {
            Window = new NriWindow { Windows = new NriWindowsWindow(Hwnd: hwnd) },
            Queue = device.GetQueue(QueueType.GRAPHICS),
            Width = 256,
            Height = 256,
            TextureNum = 3,
            Format = SwapChainFormat.BT709_G22_8BIT,
            Flags = SwapChainBits.VSYNC,
        });
        Span<PresentTiming> read = stackalloc PresentTiming[1];
        try
        {
            return $"returned {device.SwapChain.GetPresentTimings(swapChain, read)}";
        }
        catch (NriException e)
        {
            return $"{e.GetType().Name} {e.Result} {e.Message.ReplaceLineEndings(" / ")}";
        }
    }

    private static (ulong Start, ulong End) Present(NriDevice device, nint hwnd, List<PresentTiming> timings, out DisplayRefreshInfo refreshInfo)
    {
        var ext = device.SwapChain;
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var swapChain = ext.CreateSwapChain(new NriSwapChainDesc
        {
            Window = new NriWindow { Windows = new NriWindowsWindow(Hwnd: hwnd) },
            Queue = queue,
            Width = 256,
            Height = 256,
            TextureNum = 3,
            Format = SwapChainFormat.BT709_G22_8BIT,
            Flags = SwapChainBits.VSYNC | SwapChainBits.PRESENT_TIMING,
        });
        refreshInfo = ext.GetDisplayRefreshInfo(swapChain);
        var textures = swapChain.Textures;
        var acquire = textures.Select(_ => device.CreateFence(NriSwapChainExtension.SwapChainSemaphore)).ToArray();
        var release = textures.Select(_ => device.CreateFence(NriSwapChainExtension.SwapChainSemaphore)).ToArray();
        using var frameFence = device.CreateFence();
        var allocators = new[] { queue.CreateCommandAllocator(), queue.CreateCommandAllocator() };
        var commandBuffers = allocators.Select(a => a.CreateCommandBuffer()).ToArray();
        Span<PresentTiming> read = stackalloc PresentTiming[16];
        try
        {
            var present = new AccessLayoutStage { access = AccessBits.NONE, layout = Layout.PRESENT, stages = StageBits.NONE };
            var start = (ulong)Stopwatch.GetTimestamp();
            for (var frame = 0; frame < FrameNum; frame++)
            {
                PumpMessages();
                var presentId = (ulong)frame + 1;
                if (frame >= 2) GpuWork.Wait(frameFence, (ulong)frame - 1); // two frames in flight
                var slot = frame % 2;

                var acquired = acquire[frame % acquire.Length];
                Assert.Equal(NriSwapChainStatus.Ok, ext.AcquireNextTexture(swapChain, acquired, out var index)); // the window never changes size
                allocators[slot].Reset();
                var commandBuffer = commandBuffers[slot];
                commandBuffer.Begin();
                commandBuffer.Barrier(new NriTextureBarrier(textures[(int)index], GpuWork.Undefined, present));
                commandBuffer.End();
                queue.Submit([commandBuffer], [new NriFenceSubmit(acquired, 0, StageBits.ALL)], [new NriFenceSubmit(release[index], 0), new NriFenceSubmit(frameFence, presentId)]);
                Assert.Equal(NriSwapChainStatus.Ok, ext.QueuePresent(swapChain, release[index], presentId));

                var n = ext.GetPresentTimings(swapChain, read);
                for (var i = 0; i < n; i++) timings.Add(read[i]);
            }
            GpuWork.Wait(frameFence, FrameNum);
            device.WaitIdle();

            // The last presentations reach the display after the GPU is done; read until nothing new arrives for 100 ms.
            var quiet = Stopwatch.StartNew();
            while (quiet.ElapsedMilliseconds < 100)
            {
                PumpMessages();
                var n = ext.GetPresentTimings(swapChain, read);
                for (var i = 0; i < n; i++) timings.Add(read[i]);
                if (n > 0) quiet.Restart();
                Thread.Sleep(2);
            }
            return (start, (ulong)Stopwatch.GetTimestamp());
        }
        finally
        {
            foreach (var c in commandBuffers) c.Dispose();
            foreach (var a in allocators) a.Dispose();
            foreach (var f in acquire) f.Dispose();
            foreach (var f in release) f.Dispose();
        }
    }

    private static void PumpMessages()
    {
        while (PeekMessageW(out var msg, 0, 0, 0, PM_REMOVE)) DispatchMessageW(in msg);
    }

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_EX_TOPMOST = 0x00000008;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_NOACTIVATE = 0x08000000;
    private const uint PM_REMOVE = 0x0001;

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Msg msg, nint hwnd, uint filterMin, uint filterMax, uint remove);

    [LibraryImport("user32")]
    private static partial nint DispatchMessageW(in Msg msg);
}
