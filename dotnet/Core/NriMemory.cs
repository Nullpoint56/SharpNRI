// L2 — a memory allocation.
//
// NRI's memory model is Vulkan-shaped: create a resource, ask what memory it needs, allocate,
// bind. Memory is destroyed with FreeMemory, after everything bound to it.
//
// Freeing first is not an error NRI recovers from: with NRI validation on, FreeMemory reports the
// resources still bound and returns without freeing, so the allocation leaks while the handle
// would count it as gone, and on D3D12 every later D3D12CreateDevice in the process then fails with
// 0x887A0007 (AGENTS.md: Lifetime). So the device's registry counts what the binding bound into
// each allocation, and Dispose refuses while any of it lives, before NRI is called, as the device
// does for its children. The allocations of one AllocateAndBindMemory call share one count: NRI
// does not say which resource went into which, so every resource of the call holds all of them.
// A handle (readonly struct), as NRI's own Memory* is; see NriBuffer.cs.

using SharpNRI.Native;

namespace SharpNRI;

/// <summary>A device memory allocation that buffers and textures are bound into.</summary>
/// <remarks>
/// <see cref="Dispose"/> throws <see cref="InvalidOperationException"/>, and the memory
/// stays allocated and usable, while a resource bound into it or placed in it through the binding
/// is alive: <see cref="NriLegacyExtension.BindBufferMemory(ReadOnlySpan{NriBufferMemoryBinding})"/>,
/// <see cref="NriLegacyExtension.BindTextureMemory(ReadOnlySpan{NriTextureMemoryBinding})"/>,
/// <see cref="NriDevice.CreatePlacedBuffer"/>, <see cref="NriDevice.CreatePlacedTexture"/> and the
/// Legacy and RayTracing extensions' acceleration-structure and micromap binds and placements. Dispose those
/// first. The allocations <see cref="NriLegacyExtension.AllocateAndBindMemory"/> returns refuse while any
/// resource of that call is alive, each of them: NRI does not say which resource went into which.
/// A handle: copies refer to the same allocation, and <c>default</c> is no memory.
/// </remarks>
public readonly unsafe struct NriMemory : IDisposable, IEquatable<NriMemory>
{
    private readonly NriDevice? _device;
    private readonly Memory* _handle;
    private readonly ulong _generation;

    /// <summary><paramref name="group"/>: the registry group of an AllocateAndBindMemory call, or 0 for an allocation of its own.</summary>
    internal NriMemory(NriDevice device, Memory* handle, long group = 0)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _device = device;
        _handle = handle;
        _generation = device.Resources.RegisterMemory(handle, group != 0 ? group : device.Resources.NewGroup(shared: false));
    }

    /// <exception cref="InvalidOperationException">On <c>default</c>.</exception>
    public NriDevice Device => _device ?? throw new InvalidOperationException("default(NriMemory) is no memory.");

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>True once this allocation was freed through any copy of the handle.</summary>
    public bool IsDisposed => _handle is not null && !Device.Resources.IsLive(_handle, _generation);

    internal Memory* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriMemory) is no memory.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal Memory* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal Memory* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriMemory));

    internal ulong Generation => _generation;

    /// <summary>NRI's own <c>nri::Memory*</c>, for <see cref="NriApi"/> or a table the binding has no form for. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    /// <summary>
    /// Resources bound into or placed in this memory through the binding and not yet disposed; for
    /// an allocation of <see cref="NriLegacyExtension.AllocateAndBindMemory"/>, those of the whole call.
    /// </summary>
    internal int BoundResources => Device.Resources.BoundResources(_handle, _generation);

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>
    /// Frees the allocation; refuses (throws, memory stays allocated) while resources bound into it
    /// live. A no-op for a second call or a copy of a handle already disposed.
    /// </summary>
    public void Dispose()
    {
        if (_handle is null || NriObject.ProcessExiting) return;
        if (Device.Resources.ReleaseMemory(_handle, _generation))
        {
            Device.Core.FreeMemory(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriMemory other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_device, other._device);
    public override bool Equals(object? obj) => obj is NriMemory other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriMemory left, NriMemory right) => left.Equals(right);
    public static bool operator !=(NriMemory left, NriMemory right) => !left.Equals(right);
}

/// <summary>One buffer to bind into one memory at an offset. Bindings may overlap (aliasing).</summary>
public readonly unsafe record struct NriBufferMemoryBinding(NriBuffer Buffer, NriMemory Memory, ulong MemoryOffset = 0)
{
    internal BindBufferMemoryDesc ToNative() => new() { buffer = Buffer.Live, memory = Memory.Live, memoryOffset = MemoryOffset };
}

/// <summary>One texture to bind into one memory at an offset. Bindings may overlap (aliasing).</summary>
public readonly unsafe record struct NriTextureMemoryBinding(NriTexture Texture, NriMemory Memory, ulong MemoryOffset = 0)
{
    internal BindTextureMemoryDesc ToNative() => new() { texture = Texture.Live, memory = Memory.Live, memoryOffset = MemoryOffset };
}
