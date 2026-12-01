namespace SharpNRI.Native;

/// <summary>HDR10 static metadata (SMPTE ST.2086 and CTA-861.3), luminance in nits (cd/m2) Luminance must be finite and non-negative; 0 means unknown Known values must satisfy minLuminance &lt;= maxLuminance and MaxFALL &lt;= MaxCLL</summary>
public partial struct HdrMetadata
{
    /// <summary>Mastering display</summary>
    [NativeTypeName("nri::ChromaticityCoords")]
    public ChromaticityCoords redPrimary;

    [NativeTypeName("nri::ChromaticityCoords")]
    public ChromaticityCoords greenPrimary;

    [NativeTypeName("nri::ChromaticityCoords")]
    public ChromaticityCoords bluePrimary;

    [NativeTypeName("nri::ChromaticityCoords")]
    public ChromaticityCoords whitePoint;

    public float minLuminance;

    public float maxLuminance;

    /// <summary>Content aka "MaxCLL", the brightest pixel</summary>
    public float maxContentLightLevel;

    /// <summary>aka "MaxFALL", the brightest frame average</summary>
    public float maxFrameAverageLightLevel;
}
