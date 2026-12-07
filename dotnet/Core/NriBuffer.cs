// L2 — a buffer.
//
// A handle (readonly struct), as NRI's own Buffer* is: creating and destroying one allocates nothing
// managed, which a streaming renderer does every few frames. The device's registry
// (NriResourceRegistry) keeps what a class kept: whether this copy is still the live buffer
// (Dispose of a stale or second copy is a no-op), the device's live count, and the memory it is
// bound into. The handle's own members check that it is live (ObjectDisposedException);
// passed into a command it is not checked, as a pointer is not in C++.

using SharpNRI.Native;
using Buffer = SharpNRI.Native.Buffer;

namespace SharpNRI;

/// <summary>A buffer. Unbound until placed in memory unless created committed or placed.</summary>
/// <remarks>
/// A handle: copies refer to the same buffer, <see cref="Dispose"/> destroys it once (later copies
/// do nothing), and <c>default</c> is no buffer. Owned by the caller unless <see cref="IsOwned"/> is
/// false (an acceleration structure's backing buffer).
/// </remarks>
public readonly unsafe struct NriBuffer : IDisposable, IEquatable<NriBuffer>
{
    private readonly NriDevice? _device;
    private readonly Buffer* _handle;
    private readonly ulong _generation; // 0: not owned by the caller

    internal NriBuffer(NriDevice device, Buffer* handle, bool owned = true)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _device = device;
        _handle = handle;
        _generation = owned ? device.Resources.Register(handle) : 0;
    }

    private NriBuffer(Buffer* sentinel)
    {
        _handle = sentinel;
    }

    /// <summary>
    /// The <c>HAS_BUFFER</c> sentinel: tells an <see cref="NriAccelerationStructureDesc"/> that a
    /// buffer will be present at build time without naming one. Valid nowhere else.
    /// </summary>
    public static NriBuffer HasBuffer { get; } = new(NriApi.HAS_BUFFER);

    /// <exception cref="InvalidOperationException">On <see cref="HasBuffer"/> or <c>default</c>, which belong to no device.</exception>
    public NriDevice Device => _device ?? throw new InvalidOperationException(_handle == NriApi.HAS_BUFFER
        ? "NriBuffer.HasBuffer is a sentinel for AccelerationStructureDesc and has no device, desc or view."
        : "default(NriBuffer) is no buffer.");

    /// <summary>False for <c>default</c>.</summary>
    public bool IsValid => _handle is not null;

    /// <summary>False for a buffer NRI owns (an acceleration structure's backing buffer): disposing it is a no-op.</summary>
    public bool IsOwned => _generation != 0;

    /// <summary>True once this buffer was destroyed through any copy of the handle.</summary>
    public bool IsDisposed => _generation != 0 && !Device.Resources.IsLive(_handle, _generation);

    internal Buffer* Raw => _handle is not null ? _handle : throw new InvalidOperationException("default(NriBuffer) is no buffer.");

    /// <summary>The pointer, or null for <c>default</c>: an absent optional argument.</summary>
    internal Buffer* RawOrNull => _handle;

    /// <summary>The pointer for this handle's own calls: <see cref="ObjectDisposedException"/> once destroyed through any copy.</summary>
    internal Buffer* Live => _generation == 0 || Device.Resources.IsLive(_handle, _generation) ? Raw : throw new ObjectDisposedException(nameof(NriBuffer));

    /// <summary>NRI's own <c>nri::Buffer*</c>, for <see cref="NriApi"/> or a table the binding has no form for. Last resort.</summary>
    public nint NriHandle => (nint)_handle;

    internal ulong Generation => _generation;

    /// <summary>The desc NRI holds for this buffer.</summary>
    public ref readonly BufferDesc Desc => ref *Device.Core.GetBufferDesc(Live);

    /// <summary>Memory requirements for binding this buffer into memory at <paramref name="location"/>.</summary>
    public MemoryDesc GetMemoryDesc(MemoryLocation location)
    {
        MemoryDesc desc;
        Device.Core.GetBufferMemoryDesc(Live, location, &desc);
        return desc;
    }

    /// <summary>
    /// Maps a host-visible range. Persistent on D3D12 and Vulkan; <see cref="Unmap"/> flushes
    /// where the memory is not host-coherent. Not valid on <c>DEVICE</c> memory.
    /// </summary>
    /// <exception cref="NriException">
    /// With <see cref="Result.FAILURE"/> when NRI maps nothing (it returns null), carrying the error
    /// text NRI reported for this call, if it reported one (NONE maps nothing and says nothing).
    /// </exception>
    public Span<byte> Map(ulong offset, ulong size)
    {
        var p = Device.Core.MapBuffer(Live, offset, size);
        NriException.Check(p is null ? Result.FAILURE : Result.SUCCESS, "MapBuffer");
        var length = size == NriApi.WHOLE_SIZE ? Desc.size - offset : size;
        return new Span<byte>(p, checked((int)length));
    }

    /// <summary>Maps the whole buffer.</summary>
    public Span<byte> Map() => Map(0, NriApi.WHOLE_SIZE);

    public void Unmap() => Device.Core.UnmapBuffer(Live);

    /// <summary>GPU virtual address, or 0 when the backend does not support it.</summary>
    public ulong DeviceAddress => Device.Core.GetBufferDeviceAddress(Live);

    /// <summary>
    /// A view for binding as a descriptor. <paramref name="desc"/>'s <c>buffer</c> field is set by
    /// this call; leave it null.
    /// </summary>
    public NriDescriptor CreateView(BufferViewDesc desc)
    {
        desc.buffer = Live;
        Descriptor* view = null;
        NriException.Check(Device.Core.CreateBufferView(&desc, &view), "CreateBufferView");
        return new NriDescriptor(Device, view, NriDescriptorKind.BufferView);
    }

    public NriDescriptor CreateView(BufferView type, ulong offset = 0, ulong size = NriApi.WHOLE_SIZE, Format format = Format.UNKNOWN, uint structureStride = 0) =>
        CreateView(new BufferViewDesc { type = type, offset = offset, size = size, format = format, structureStride = structureStride });

    /// <summary><c>ID3D12Resource*</c> on D3D12, <c>VkBuffer</c> on Vulkan. Last resort.</summary>
    public ulong GetNativeObject() => Device.Core.GetBufferNativeObject(Live);

    /// <summary>
    /// A new handle to the buffer's memory, which the caller owns (<see cref="NriSharedHandle"/>). Throws with
    /// <see cref="Result.INVALID_ARGUMENT"/> for a buffer not created shared (<see cref="NriDevice.CreateSharedBuffer"/>).
    /// </summary>
    public NriSharedHandle GetSharedHandle()
    {
        SharedHandle h;
        NriException.Check(Device.Core.GetBufferSharedHandle(Live, &h), "GetBufferSharedHandle");
        return NriSharedHandle.From(Device, in h);
    }

    /// <summary>Sets a debug name, shown by validation layers and GPU debuggers. D3D skips a buffer not yet bound to memory.</summary>
    public void SetDebugName(string name) => SetDebugName(name.AsSpan());

    /// <summary><see cref="SetDebugName(string)"/> from characters, so a per-object name needs no string.</summary>
    public void SetDebugName(ReadOnlySpan<char> name) => Interop.Utf8.SetDebugName(Device, Live, name);

    /// <summary>Bound into or placed in <paramref name="memory"/>, which then refuses disposal while this buffer lives.</summary>
    internal void BoundTo(NriMemory memory) => Device.Resources.Bind(_handle, _generation, memory.Raw, memory.Generation);

    /// <summary>Destroys the buffer. A no-op for a buffer NRI owns, a second call, or a copy of a handle already disposed.</summary>
    public void Dispose()
    {
        if (_generation == 0 || NriObject.ProcessExiting) return;
        if (Device.Resources.Release(_handle, _generation))
        {
            Device.Core.DestroyBuffer(_handle);
            Device.Resources.Destroyed();
        }
    }

    public bool Equals(NriBuffer other) => _handle == other._handle && _generation == other._generation && ReferenceEquals(_device, other._device);
    public override bool Equals(object? obj) => obj is NriBuffer other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((nint)_handle, _generation);
    public static bool operator ==(NriBuffer left, NriBuffer right) => left.Equals(right);
    public static bool operator !=(NriBuffer left, NriBuffer right) => !left.Equals(right);
}
