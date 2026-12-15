namespace SharpNRI.Native;

/// <summary>Synchronize command buffers and use a thread-safe Streamer or synchronize it yourself. NRI synchronizes access to shared "ImTextureData"</summary>
public unsafe partial struct ImguiInterface
{
    [NativeTypeName("Result (*)(Device &, const ImguiDesc &, Imgui *&) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Device*, ImguiDesc*, Imgui**, Result> CreateImgui;

    [NativeTypeName("void (*)(Imgui *) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<Imgui*, void> DestroyImgui;

    /// <summary>Command buffer {</summary>
    [NativeTypeName("void (*)(CommandBuffer &, Streamer &, Imgui &, const CopyImguiDataDesc &, ImguiRenderData &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, Streamer*, Imgui*, CopyImguiDataDesc*, ImguiRenderData*, void> CmdCopyImguiData;

    /// <summary>Changes the descriptor pool, pipeline layout and pipeline. The caller handles barriers</summary>
    [NativeTypeName("void (*)(CommandBuffer &, const ImguiRenderData &, const DrawImguiDesc &) __attribute__((stdcall))")]
    public delegate* unmanaged[Stdcall]<CommandBuffer*, ImguiRenderData*, DrawImguiDesc*, void> CmdDrawImgui;
}
