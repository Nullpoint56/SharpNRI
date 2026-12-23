// L1 — DirectStorage's DLLs, found beside the application.
//
// NRI's D3D12 backend loads "dstorage.dll" by name, and that loads "dstoragecore.dll" the same way:
// Windows looks beside the executable. That is the application's directory for an apphost, but not for
// "dotnet App.dll" or a test host, where the Loader extension would then be missing although the DLLs were
// shipped (measured: loading only the first one leaves DStorageGetFactory failing). A module already loaded
// is found by its name wherever it came from, so loading both from the application's directory covers it.

using System.Runtime.InteropServices;

namespace SharpNRI;

internal static class DirectStorageLibrary
{
    private static bool _loaded;

    /// <summary>Loads the two DLLs from the application's directory, if they are there and not loaded yet; they stay loaded.</summary>
    public static void LoadBesideTheApplication()
    {
        if (_loaded || !OperatingSystem.IsWindows()) return;
        var core = Path.Combine(AppContext.BaseDirectory, "dstoragecore.dll");
        var library = Path.Combine(AppContext.BaseDirectory, "dstorage.dll");
        // A second load by a racing thread only counts a reference
        _loaded = File.Exists(core) && File.Exists(library) && NativeLibrary.TryLoad(core, out _) && NativeLibrary.TryLoad(library, out _);
    }
}
