namespace SharpNRI.Native;

/// <summary>Rate bounds describe the current configuration</summary>
public partial struct DisplayRefreshInfo
{
    /// <summary>Hz, 0 - unknown</summary>
    public float minRefreshRate;

    /// <summary>Hz, 0 - unknown</summary>
    public float maxRefreshRate;

    /// <summary>Hz, configured rate (not instantaneous VRR), 0 - unknown</summary>
    public float nominalRefreshRate;

    [NativeTypeName("nri::VariableRefreshSupport")]
    public VariableRefreshSupport variableRefreshSupport;

    [NativeTypeName("nri::DisplayRefreshMode")]
    public DisplayRefreshMode refreshMode;
}
