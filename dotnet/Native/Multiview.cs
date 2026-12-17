namespace SharpNRI.Native;

[NativeTypeName("uint8_t")]
public enum Multiview : byte
{
    /// <summary>View instances go to statically assigned corresponding attachment layers, "viewMask" for rendering must match the one used for pipeline creation (VK style). Prefer for multiview into attachment arrays requires "features.layerBasedMultiview"</summary>
    LAYER_BASED,
    /// <summary>View instances go to statically assigned corresponding viewports (D3D11 style). Prefer for fixed viewport routing. D3D11/METAL: "viewMask" for pipeline creation is unused requires "features.viewportBasedMultiview"</summary>
    VIEWPORT_BASED,
    /// <summary>Destination "viewport" and/or "layer" must be set in shaders explicitly, "viewMask" for rendering can be &lt; than the one used for pipeline creation (D3D12 style). Prefer for shader-controlled routing requires "features.flexibleMultiview" (METAL: native shaders only, DXIL lacks "SV_ViewID")</summary>
    FLEXIBLE,
    MAX_NUM,
}
