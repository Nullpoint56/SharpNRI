// L2 — a texture.
//
// A handle (readonly struct), as NRI's own Texture* is; see NriBuffer.cs for what the device's
// registry keeps in its place.

using SharpNRI.Native;

namespace SharpNRI;

/// <summary>A texture. Unbound until placed in memory unless created committed or placed.</summary>
/// <remarks>
/// A handle: copies refer to the same texture, <see cref="Dispose"/> destroys it once (later copies
/// do nothing), and <c>default</c> is no texture. Owned by the caller unless <see cref="IsOwned"/>
/// is false (a swap chain's texture).
/// </remarks>
public readonly unsafe struct NriTexture : IDisposable, IEquatable<NriTexture>
{
    private readonly NriDevice? _device;
    private readonly Texture* _handle;
    private readonly ulong _generation; // 0: not owned by the caller

    internal NriTexture(NriDevice device, Texture* handle) : this(device, handle, owned: true)
    {
    }

    /// <summary>
    /// <paramref name="owned"/> false: a texture another NRI object owns (a swap chain's), not
    /// counted as a device child; disposing it is a no-op.
    /// </summary>
    internal NriTexture(NriDevice device, Texture* handle, bool owned)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _device = device;
        _handle = handle;
        _generation = owned ? device.Resources.Register(handle) : 0;
    }

    /// <exception cref="InvalidOperationException">On <c>default</c>.</exception>
    public NriDevice Device => _device ?? throw new InvalidOperationException("default(NriTexture) is no texture.");

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>False for a texture NRI owns (a swap chain texture): disposing it is a no-op.</summary>
    public bool IsOwned => _generation != 0;

    /// <summary>True once this texture was destroyed through any copy of the handle.</summary>
    public bool IsDisposed => _generation != 0 && !Device.Resources.IsLive(_handle, _generation);

    internal Texture* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriTexture) is no texture.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal Texture* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal Texture* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriTexture));

    /// <summary>NRI's own <c>nri::Texture*</c>, for <see cref="NriApi"/> or a table the binding has no form for. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    /// <summary>The desc NRI holds for this texture, with NRI's defaults filled in.</summary>
    public ref readonly TextureDesc Desc => ref *Device.Core.GetTextureDesc(Live);

    /// <summary>Memory requirements for binding this texture into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetMemoryDesc(MemoryLocation location)
    {
        MemoryDesc desc;
        Device.Core.GetTextureMemoryDesc(Live, location, &desc);
        return desc;
    }

    /// <summary>
    /// A view for binding as a descriptor or attachment. <paramref name="desc"/>'s <c>texture</c>
    /// field is set by this call; leave it null.
    /// </summary>
    public NriDescriptor CreateView(TextureViewDesc desc)
    {
        desc.texture = Live;
        Descriptor* view = null;
        NriException.Check(Device.Core.CreateTextureView(&desc, &view), "CreateTextureView");
        return new NriDescriptor(Device, view, NriDescriptorKind.TextureView);
    }

    /// <summary>A view of the whole texture with the given usage and format.</summary>
    public NriDescriptor CreateView(TextureView type, Format format) =>
        CreateView(new TextureViewDesc
        {
            type = type,
            format = format,
            mipNum = NriApi.REMAINING,
            layerNum = NriApi.REMAINING,
            sliceNum = NriApi.REMAINING,
            planes = PlaneBits.ALL,
        });

    /// <summary><c>ID3D12Resource*</c> on D3D12, <c>VkImage</c> on Vulkan. Last resort.</summary>
    public ulong GetNativeObject() => Device.Core.GetTextureNativeObject(Live);

    /// <summary>
    /// A new handle to the texture's memory, which the caller owns (<see cref="NriSharedHandle"/>). Throws with
    /// <see cref="Result.INVALID_ARGUMENT"/> for a texture not created shared (<see cref="NriDevice.CreateSharedTexture"/>).
    /// </summary>
    public NriSharedHandle GetSharedHandle()
    {
        SharedHandle h;
        NriException.Check(Device.Core.GetTextureSharedHandle(Live, &h), "GetTextureSharedHandle");
        return NriSharedHandle.From(Device, in h);
    }

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers. D3D skips a texture not yet bound to memory.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>Bound into or placed in <paramref name="memory"/>, which then refuses disposal while this texture lives.</summary>
    internal void BoundTo(NriMemory memory) => Device.Resources.Bind(_handle, _generation, memory.Raw, memory.Generation);

    /// <summary>Destroys the texture. A no-op for a texture NRI owns, a second call, or a copy of a handle already disposed.</summary>
    public void Dispose()
    {
        if (_generation == 0 || NriObject.ProcessExiting) return;
        if (Device.Resources.Release(_handle, _generation))
        {
            Device.Core.DestroyTexture(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriTexture other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_device, other._device);
    public override bool Equals(object? obj) => obj is NriTexture other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriTexture left, NriTexture right) => left.Equals(right);
    public static bool operator !=(NriTexture left, NriTexture right) => !left.Equals(right);
}
