using System.Runtime.InteropServices;

namespace SharpNRI.Native;

/// <summary>D3D12/D3D11: color attachment clears convert integer values through float. All integers in [-2^24; 2^24] are exact; larger magnitudes may round</summary>
[StructLayout(LayoutKind.Explicit)]
public partial struct ClearValue
{
    [FieldOffset(0)]
    [NativeTypeName("nri::DepthStencil")]
    public DepthStencil depthStencil;

    [FieldOffset(0)]
    [NativeTypeName("nri::Color")]
    public Color color;
}
