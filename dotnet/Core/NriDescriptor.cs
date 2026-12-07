// L2 — a descriptor: a sampler, a buffer view or a texture view.
//
// NRI has one Descriptor type for all three and one DestroyDescriptor. The kind is kept on the
// handle only so a mistake reads as a message rather than a validation-layer error. A handle
// (readonly struct), as NRI's own Descriptor* is; see NriBuffer.cs for what the device's registry
// keeps in its place.

using SharpNRI.Native;

namespace SharpNRI;

public enum NriDescriptorKind : byte
{
    Sampler,
    BufferView,
    TextureView,
}

/// <summary>A descriptor. Written into descriptor sets, bound as an attachment, or set as a root descriptor.</summary>
/// <remarks>
/// A handle: copies refer to the same descriptor, <see cref="Dispose"/> destroys it once (later
/// copies do nothing), and <c>default</c> is no descriptor.
/// </remarks>
public readonly unsafe struct NriDescriptor : IDisposable, IEquatable<NriDescriptor>
{
    private readonly NriDevice? _device;
    private readonly Descriptor* _handle;
    private readonly ulong _generation;

    internal NriDescriptor(NriDevice device, Descriptor* handle, NriDescriptorKind kind)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _device = device;
        _handle = handle;
        Kind = kind;
        _generation = device.Resources.Register(handle);
    }

    /// <exception cref="InvalidOperationException">On <c>default</c>.</exception>
    public NriDevice Device => _device ?? throw new InvalidOperationException("default(NriDescriptor) is no descriptor.");

    public NriDescriptorKind Kind { get; }

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>True once this descriptor was destroyed through any copy of the handle.</summary>
    public bool IsDisposed => _handle is not null && !Device.Resources.IsLive(_handle, _generation);

    internal Descriptor* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriDescriptor) is no descriptor.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal Descriptor* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal Descriptor* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriDescriptor));

    /// <summary>NRI's own <c>nri::Descriptor*</c>, for <see cref="NriApi"/> or a table the binding has no form for. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    /// <summary>
    /// <c>D3D12_CPU_DESCRIPTOR_HANDLE</c> on D3D12; <c>VkImageView</c>, <c>VkBufferView</c> or
    /// <c>VkSampler</c> on Vulkan. Last resort.
    /// </summary>
    public ulong GetNativeObject() => Device.Core.GetDescriptorNativeObject(Live);

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>Destroys the descriptor. A no-op for a second call or a copy of a handle already disposed.</summary>
    public void Dispose()
    {
        if (_handle is null || NriObject.ProcessExiting) return;
        if (Device.Resources.Release(_handle, _generation))
        {
            Device.Core.DestroyDescriptor(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriDescriptor other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_device, other._device);
    public override bool Equals(object? obj) => obj is NriDescriptor other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriDescriptor left, NriDescriptor right) => left.Equals(right);
    public static bool operator !=(NriDescriptor left, NriDescriptor right) => !left.Equals(right);
}
