// Buffers, textures, descriptors, memory, acceleration structures and micromaps are handles
// (readonly structs), as NRI's own pointers are. The device's registry keeps what the class
// wrappers kept: whether a copy is still the live object, the device's live count, and the memory a
// resource is in (NriResourceRegistry.cs). NONE returns the same dummy pointer for every object,
// so on NONE a stale copy and a new object really do share a pointer: the case the generation is
// for.

using SharpNRI.Native;
using Xunit;

namespace SharpNRI.Tests;

public sealed class ResourceHandleTests
{
    private static readonly BufferDesc Desc = new() { size = 256, usage = BufferUsageBits.SHADER_RESOURCE_STORAGE };

    /// <summary>
    /// A copy of a handle taken before Dispose neither destroys nor reports as live the object that
    /// NRI later creates at the same pointer, and a second Dispose of any copy is a no-op.
    /// </summary>
    [Fact]
    public void A_stale_copy_does_not_destroy_the_object_created_at_the_same_pointer()
    {
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(GraphicsAPI.NONE, messages);
        var live = device.LiveObjects;

        var first = device.CreateCommittedBuffer(MemoryLocation.DEVICE, Desc);
        var copy = first;
        first.Dispose();
        Assert.True(copy.IsDisposed);
        Assert.Equal(live, device.LiveObjects);

        var second = device.CreateCommittedBuffer(MemoryLocation.DEVICE, Desc);
        Assert.Equal(first.NriHandle, second.NriHandle); // NONE: one dummy pointer for every object
        Assert.NotEqual(first, second);

        copy.Dispose();
        first.Dispose();
        Assert.False(second.IsDisposed);
        Assert.Equal(live + 1, device.LiveObjects);

        second.Dispose();
        second.Dispose();
        Assert.True(second.IsDisposed);
        Assert.Equal(live, device.LiveObjects);
    }

    /// <summary>
    /// <c>default</c> is no object: valid nowhere, disposing it does nothing, and reaching NRI through
    /// it throws instead of passing a null pointer.
    /// </summary>
    [Fact]
    public void A_default_handle_is_no_object()
    {
        var buffer = default(NriBuffer);
        Assert.False(buffer.IsValid);
        Assert.False(buffer.IsDisposed);
        buffer.Dispose();
        Assert.Throws<InvalidOperationException>(() => buffer.Device);
        Assert.Throws<InvalidOperationException>(() => buffer.Desc);

        var texture = default(NriTexture);
        texture.Dispose();
        Assert.Throws<InvalidOperationException>(() => texture.CreateView(TextureView.TEXTURE, Format.RGBA8_UNORM));
        default(NriDescriptor).Dispose();
        default(NriMemory).Dispose();
        default(NriAccelerationStructure).Dispose();
        default(NriMicromap).Dispose();
    }

    /// <summary>
    /// The device refuses disposal while a resource lives, counting through copies: one live buffer
    /// with three copies is one child, gone after one Dispose.
    /// </summary>
    [Fact]
    public void The_device_counts_a_resource_once_whatever_its_copies()
    {
        var messages = new List<NriMessage>();
        var device = TestDevice.Create(GraphicsAPI.NONE, messages);
        var live = device.LiveObjects;
        var buffer = device.CreateCommittedBuffer(MemoryLocation.DEVICE, Desc);
        NriBuffer[] copies = [buffer, buffer, buffer];
        Assert.Equal(live + 1, device.LiveObjects);

        Assert.Throws<InvalidOperationException>(device.Dispose);
        copies[1].Dispose();
        foreach (var c in copies) c.Dispose();
        Assert.Equal(live, device.LiveObjects);
        device.Dispose();
    }
}
