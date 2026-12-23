// Which D3D12 runtime a device runs on: the file its COM vtable lives in. NRI says only which
// ID3D12Device version it found, which names no runtime and no directory.

using System.Diagnostics;

namespace SharpNRI.Tests;

internal static unsafe class D3D12Runtime
{
    /// <summary>The module holding the first vtable entry (QueryInterface) of a COM object, or null.</summary>
    internal static ProcessModule? ModuleOf(nint comObject)
    {
        var queryInterface = (nint)(*(void***)comObject)[0];
        foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
            if (queryInterface >= m.BaseAddress && queryInterface < m.BaseAddress + m.ModuleMemorySize)
                return m;
        return null;
    }

    /// <summary>The directory of the runtime behind a device: of its <c>D3D12Core.dll</c>, or of the <c>D3D12SDKLayers.dll</c> beside it that wraps a validated device.</summary>
    internal static string DirectoryOf(NriDevice device) => Path.GetDirectoryName(ModuleOf(device.GetNativeObject())?.FileName) ?? "no module";
}
