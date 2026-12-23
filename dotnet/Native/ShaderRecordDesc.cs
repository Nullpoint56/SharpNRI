namespace SharpNRI.Native;

/// <summary>One inline constant block shared by all shader groups in the pipeline; values come from each shader binding table record</summary>
public partial struct ShaderRecordDesc
{
    /// <summary>"b" register for DXIL; ignored for SPIRV and native Metal</summary>
    [NativeTypeName("uint32_t")]
    public uint registerIndex;

    /// <summary>DXIL register space; the binding must not overlap the global pipeline layout</summary>
    [NativeTypeName("uint32_t")]
    public uint registerSpace;

    /// <summary>0 disables record data; otherwise a multiple of 4, &lt;= "shaderStage.rayTracing.shaderRecordMaxSize"</summary>
    [NativeTypeName("uint32_t")]
    public uint size;
}
