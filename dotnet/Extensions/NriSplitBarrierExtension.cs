// L3 — the SplitBarrier extension (NRISplitBarrier.h, patch 0057 on next).
//
// A barrier recorded in two halves: Begin after the work that produces, End before the work that
// consumes, so the GPU can resolve it while the work recorded in between runs. D3D12: the same
// barrier twice, D3D12_BARRIER_SYNC_SPLIT on the begin's after side and the end's before side
// (without enhanced barriers, and for video buffers, the whole barrier happens at End). Vulkan: an
// event, vkCmdSetEvent2 at Begin, vkCmdWaitEvents2 and vkCmdResetEvent2 at End. UNSUPPORTED on
// D3D11, WebGPU and Metal, and on Vulkan without synchronization2 or (portability) events.
//
// Begin and End take the same barriers, in the same command buffer, outside rendering, with no
// ownership transfers and no HOST stage, and no other barrier on the same resources in between.
// The whole barrier happens at End for D3D12 global barriers (they cannot be split) and for Vulkan
// COPY queues (no events there). Reusing an NriSplitBarrier needs an execution dependency over all
// stages between the uses, or the earlier use completed: on Vulkan set and reset of one event are
// unordered, so keep one per use per frame in flight. Not thread safe, per NRI.

using SharpNRI.Interop;
using SharpNRI.Native;

namespace SharpNRI;

/// <summary>NRI's <c>SplitBarrierInterface</c>. Acquire through <see cref="NriDevice.SplitBarrier"/>.</summary>
public sealed unsafe class NriSplitBarrierExtension
{
    internal readonly SplitBarrierInterface Table;

    internal NriSplitBarrierExtension(NriDevice device, in SplitBarrierInterface table)
    {
        Device = device;
        Table = table;
    }

    public NriDevice Device { get; }

    internal static bool TryAcquire(NriDevice device, out NriSplitBarrierExtension? extension)
    {
        if (InterfaceTable.TryAcquire<SplitBarrierInterface>(device.Raw, "SplitBarrierInterface", out var table))
        {
            extension = new NriSplitBarrierExtension(device, in table);
            return true;
        }
        extension = null;
        return false;
    }

    /// <summary><c>CreateSplitBarrier</c>: the object that pairs a <c>Begin</c> with its <c>End</c>.</summary>
    public NriSplitBarrier Create()
    {
        SplitBarrier* handle = null;
        NriException.Check(Table.CreateSplitBarrier(Device.Raw, &handle), "CreateSplitBarrier");
        return new NriSplitBarrier(this, handle);
    }

    /// <summary><c>CmdBeginSplitBarrier</c>: the first half, after the work the barriers' before sides name.</summary>
    public void Begin(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, ReadOnlySpan<GlobalBarrierDesc> globals, ReadOnlySpan<NriBufferBarrier> buffers, ReadOnlySpan<NriTextureBarrier> textures) =>
        Record(Table.CmdBeginSplitBarrier, commandBuffer, splitBarrier, globals, buffers, textures);

    /// <summary><c>CmdEndSplitBarrier</c>: the second half, with the same barriers, before the work the after sides name.</summary>
    public void End(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, ReadOnlySpan<GlobalBarrierDesc> globals, ReadOnlySpan<NriBufferBarrier> buffers, ReadOnlySpan<NriTextureBarrier> textures) =>
        Record(Table.CmdEndSplitBarrier, commandBuffer, splitBarrier, globals, buffers, textures);

    public void Begin(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in GlobalBarrierDesc global) => Begin(commandBuffer, splitBarrier, new ReadOnlySpan<GlobalBarrierDesc>(in global), [], []);
    public void End(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in GlobalBarrierDesc global) => End(commandBuffer, splitBarrier, new ReadOnlySpan<GlobalBarrierDesc>(in global), [], []);
    public void Begin(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in NriBufferBarrier buffer) => Begin(commandBuffer, splitBarrier, [], new ReadOnlySpan<NriBufferBarrier>(in buffer), []);
    public void End(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in NriBufferBarrier buffer) => End(commandBuffer, splitBarrier, [], new ReadOnlySpan<NriBufferBarrier>(in buffer), []);
    public void Begin(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in NriTextureBarrier texture) => Begin(commandBuffer, splitBarrier, [], [], new ReadOnlySpan<NriTextureBarrier>(in texture));
    public void End(NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier, in NriTextureBarrier texture) => End(commandBuffer, splitBarrier, [], [], new ReadOnlySpan<NriTextureBarrier>(in texture));

    // The same native arrays NriCommandBuffer.Barrier builds, on the stack: a frame allocates nothing.
    private static void Record(delegate* unmanaged[Stdcall]<CommandBuffer*, SplitBarrier*, BarrierDesc*, void> half, NriCommandBuffer commandBuffer, NriSplitBarrier splitBarrier,
        ReadOnlySpan<GlobalBarrierDesc> globals, ReadOnlySpan<NriBufferBarrier> buffers, ReadOnlySpan<NriTextureBarrier> textures)
    {
        var nativeBuffers = stackalloc BufferBarrierDesc[buffers.Length];
        for (var i = 0; i < buffers.Length; i++) nativeBuffers[i] = buffers[i].ToNative();

        var nativeTextures = stackalloc TextureBarrierDesc[textures.Length];
        for (var i = 0; i < textures.Length; i++) nativeTextures[i] = textures[i].ToNative();

        fixed (GlobalBarrierDesc* nativeGlobals = globals)
        {
            var desc = new BarrierDesc
            {
                globals = nativeGlobals,
                globalNum = (uint)globals.Length,
                buffers = nativeBuffers,
                bufferNum = (uint)buffers.Length,
                textures = nativeTextures,
                textureNum = (uint)textures.Length,
            };
            half(commandBuffer.Raw, splitBarrier.Raw, &desc);
        }
    }
}

/// <summary>NRI's <c>SplitBarrier</c>: pairs the two halves of a split barrier (D3D12: nothing; Vulkan: a <c>VkEvent</c>).</summary>
public sealed unsafe class NriSplitBarrier : NriObject
{
    internal NriSplitBarrier(NriSplitBarrierExtension extension, SplitBarrier* handle) : base(handle, "NriSplitBarrier")
    {
        Extension = extension;
        extension.Device.ChildCreated();
    }

    public NriSplitBarrierExtension Extension { get; }
    public override NriDevice Device => Extension.Device;

    internal SplitBarrier* Raw => (SplitBarrier*)Handle;

    private protected override void Destroy(void* handle) => Extension.Table.DestroySplitBarrier((SplitBarrier*)handle);
}

public sealed unsafe partial class NriDevice
{
    private NriSplitBarrierExtension? _splitBarrier;
    private bool _splitBarrierProbed;

    /// <summary>The SplitBarrier extension, or null when the backend lacks it.</summary>
    public NriSplitBarrierExtension? TrySplitBarrier
    {
        get
        {
            if (!_splitBarrierProbed)
            {
                NriSplitBarrierExtension.TryAcquire(this, out var e);
                _splitBarrier = e;
                _splitBarrierProbed = true;
            }
            return _splitBarrier;
        }
    }

    /// <summary>The SplitBarrier extension. Throws <see cref="NriUnsupportedException"/> when absent.</summary>
    public NriSplitBarrierExtension SplitBarrier =>
        TrySplitBarrier ?? throw new NriUnsupportedException("nriGetInterface(SplitBarrierInterface)");
}
