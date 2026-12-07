namespace SharpNRI.Native;

/// <summary>Available if "nriGetInterface" succeeds (VK: requires "synchronization2" and, on portability devices, "events") Threadsafe: no</summary>
public unsafe partial struct SplitBarrierInterface
{
    /// <summary>Create</summary>
    [NativeTypeName("Result (*)(Device &, SplitBarrier *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, SplitBarrier**, Result> CreateSplitBarrier;

    [NativeTypeName("void (*)(SplitBarrier *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SplitBarrier*, void> DestroySplitBarrier;

    /// <summary>Command buffer { Barrier (outside of rendering), split in two halves: - "CmdEndSplitBarrier" must follow "CmdBeginSplitBarrier" in the same command buffer, with the same "splitBarrier" and the same "barrierDesc" - work recorded in between neither waits for the "before" scope nor is waited for by the "after" scope - no other barrier may name the same resources in between - ownership transfers ("srcQueue" / "dstQueue") and "StageBits::HOST" are not allowed - a "SplitBarrier" can be begun again after "CmdEndSplitBarrier" once an execution dependency covering all stages separates the uses, or the earlier use has completed on the GPU (i.e. one "SplitBarrier" per use in each frame in flight) - the whole barrier happens in "CmdEndSplitBarrier" for: global barriers (D3D12), video buffers and devices without enhanced barriers (D3D12), "COPY" queues (VK)</summary>
    [NativeTypeName("void (*)(CommandBuffer &, SplitBarrier &, const BarrierDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, SplitBarrier*, BarrierDesc*, void> CmdBeginSplitBarrier;

    [NativeTypeName("void (*)(CommandBuffer &, SplitBarrier &, const BarrierDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, SplitBarrier*, BarrierDesc*, void> CmdEndSplitBarrier;
}
