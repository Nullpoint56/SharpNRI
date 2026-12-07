namespace SharpNRI.Native;

/// <summary>Threadsafe: no</summary>
public unsafe partial struct SplitBarrierInterface
{
    /// <summary>Create</summary>
    [NativeTypeName("Result (*)(Device &, SplitBarrier *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, SplitBarrier**, Result> CreateSplitBarrier;

    [NativeTypeName("void (*)(SplitBarrier *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<SplitBarrier*, void> DestroySplitBarrier;

    /// <summary>Command buffer { Barrier (outside of rendering), split in two halves: - "CmdEndSplitBarrier" must follow "CmdBeginSplitBarrier" in the same command buffer, with the same "splitBarrier" and the same "barrierDesc" - work recorded in between neither waits for the "before" scope nor is waited for by the "after" scope - a "SplitBarrier" can be reused after "CmdEndSplitBarrier", but not begun again before it - ownership transfers ("srcQueue" / "dstQueue") are not allowed - D3D12: without enhanced barriers and for video buffers the whole barrier happens in "CmdEndSplitBarrier"</summary>
    [NativeTypeName("void (*)(CommandBuffer &, SplitBarrier &, const BarrierDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, SplitBarrier*, BarrierDesc*, void> CmdBeginSplitBarrier;

    [NativeTypeName("void (*)(CommandBuffer &, SplitBarrier &, const BarrierDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, SplitBarrier*, BarrierDesc*, void> CmdEndSplitBarrier;
}
