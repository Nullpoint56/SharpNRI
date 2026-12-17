// L2 — the device's Create* surface, one method per CoreInterface entry, plus Helper's
// QueryVideoMemoryInfo and nriGetSupportedDepthFormat. The Vulkan-style create and bind are NriLegacyExtension's.

using System.Diagnostics.CodeAnalysis;
using SharpNRI.Native;
using Buffer = SharpNRI.Native.Buffer;

namespace SharpNRI;

public sealed unsafe partial class NriDevice
{
    /// <summary>A timeline fence (NRI's <c>FenceDesc</c>: <paramref name="initialValue"/>; <see cref="NriSwapChainExtension.SwapChainSemaphore"/> makes it a binary semaphore).</summary>
    public NriFence CreateFence(ulong initialValue = 0) => CreateFence(new FenceDesc { initialValue = initialValue });

    public NriFence CreateFence(in FenceDesc desc)
    {
        Fence* handle = null;
        fixed (FenceDesc* p = &desc) NriException.Check(Core.CreateFence(Raw, p, &handle), "CreateFence");
        return new NriFence(this, handle);
    }

    /// <summary>
    /// A timeline fence that can be exported (<c>FenceDesc::shared</c>; needs
    /// <c>Desc.features.sharedFences</c>): Vulkan <c>VkExportSemaphoreCreateInfo</c>, D3D12
    /// <c>D3D12_FENCE_FLAG_SHARED</c>. Export it with <see cref="NriFence.GetSharedHandle"/>. Throws
    /// <see cref="NriUnsupportedException"/> where Vulkan cannot export a semaphore of that type.
    /// <see cref="NriSwapChainExtension.SwapChainSemaphore"/> as <paramref name="initialValue"/> makes it
    /// binary instead (<see cref="CreateSharedBinaryFence"/>).
    /// </summary>
    public NriFence CreateSharedFence(ulong initialValue = 0) => CreateFence(new FenceDesc { initialValue = initialValue, shared = 1 });

    /// <summary>
    /// An exportable binary semaphore (<c>FenceDesc { SWAPCHAIN_SEMAPHORE, shared }</c>), the object an
    /// external compositor imports as an opaque NT handle or file descriptor. Vulkan only; D3D12 has
    /// no binary fences and throws <see cref="NriUnsupportedException"/>, though it reports
    /// <c>features.sharedFences</c> (its timeline fences export): probe with
    /// <see cref="TryCreateSharedBinaryFence"/>.
    /// </summary>
    /// <remarks>
    /// Binary semantics: every signal must be followed by exactly one wait before the next signal,
    /// across both sides of the export. In <see cref="NriFenceSubmit"/> the value is ignored (pass 0);
    /// <see cref="NriFence.Value"/> and <see cref="NriFence.Wait"/> must not be used on it.
    /// </remarks>
    public NriFence CreateSharedBinaryFence() => CreateSharedFence(NriApi.SWAPCHAIN_SEMAPHORE);

    // ---------------------------------------------------------------- shared objects, probing
    //
    // NRI answers UNSUPPORTED without a message when it cannot export what was asked, and no feature
    // bit predicts every case: features.sharedFences is 1 on D3D12 (timeline fences export) while a
    // binary one is UNSUPPORTED there, and Vulkan asks the driver per buffer usage, image format,
    // usage, size and sample count. The Try forms answer that case with false; every other failure
    // still throws.

    /// <summary><see cref="CreateSharedFence"/>, answering false instead of throwing <see cref="NriUnsupportedException"/>.</summary>
    public bool TryCreateSharedFence([NotNullWhen(true)] out NriFence? fence, ulong initialValue = 0)
    {
        var desc = new FenceDesc { initialValue = initialValue, shared = 1 };
        Fence* handle = null;
        fence = TryCreate(Core.CreateFence(Raw, &desc, &handle), "CreateFence") ? new NriFence(this, handle) : null;
        return fence is not null;
    }

    /// <summary>
    /// <see cref="CreateSharedBinaryFence"/>, answering false where NRI cannot export a binary
    /// semaphore: always on D3D12, which has none, whatever <c>features.sharedFences</c> says.
    /// </summary>
    public bool TryCreateSharedBinaryFence([NotNullWhen(true)] out NriFence? fence) => TryCreateSharedFence(out fence, NriApi.SWAPCHAIN_SEMAPHORE);

    /// <summary><see cref="CreateSharedBuffer"/>, answering false where Vulkan cannot export a buffer of that usage.</summary>
    public bool TryCreateSharedBuffer(in BufferDesc desc, out NriBuffer buffer, float priority = 0)
    {
        var shared = desc;
        shared.shared = 1;
        Buffer* handle = null;
        buffer = TryCreate(Core.CreateCommittedBuffer(Raw, MemoryLocation.DEVICE, priority, &shared, &handle), "CreateCommittedBuffer") ? new NriBuffer(this, handle) : default;
        return buffer.IsValid;
    }

    /// <summary><see cref="CreateSharedTexture"/>, answering false where Vulkan cannot export an image of that format, usage, size or sample count.</summary>
    public bool TryCreateSharedTexture(in TextureDesc desc, out NriTexture texture, float priority = 0)
    {
        var shared = desc;
        shared.shared = 1;
        Texture* handle = null;
        texture = TryCreate(Core.CreateCommittedTexture(Raw, MemoryLocation.DEVICE, priority, &shared, &handle), "CreateCommittedTexture") ? new NriTexture(this, handle) : default;
        return texture.IsValid;
    }

    // UNSUPPORTED is the answer, not an error: forget what was reported (NRI reports nothing then,
    // a layer might) so no later call's exception carries it.
    private static bool TryCreate(Result result, string call)
    {
        if (result == Result.UNSUPPORTED)
        {
            NriException.ClearReported();
            return false;
        }
        NriException.Check(result, call);
        return true;
    }

    public NriDescriptorPool CreateDescriptorPool(in DescriptorPoolDesc desc)
    {
        DescriptorPool* handle = null;
        fixed (DescriptorPoolDesc* p = &desc) NriException.Check(Core.CreateDescriptorPool(Raw, p, &handle), "CreateDescriptorPool");
        return new NriDescriptorPool(this, handle);
    }

    public NriPipelineLayout CreatePipelineLayout(NriPipelineLayoutDesc desc) => NriPipelineLayout.Create(this, desc);

    public NriPipeline CreateGraphicsPipeline(NriGraphicsPipelineDesc desc) => NriPipeline.CreateGraphics(this, desc);

    public NriPipeline CreateComputePipeline(NriComputePipelineDesc desc) => NriPipeline.CreateCompute(this, desc);

    /// <summary>A pipeline cache, primed with <paramref name="data"/> from an earlier <see cref="NriPipelineCache.GetData"/>, or empty.</summary>
    /// <exception cref="NriException">With <see cref="Result.OUT_OF_DATE"/> when the data is stale; start over with an empty cache.</exception>
    public NriPipelineCache CreatePipelineCache(ReadOnlySpan<byte> data = default)
    {
        PipelineCache* handle = null;
        fixed (byte* p = data)
        {
            var desc = new PipelineCacheDesc { data = p, size = (ulong)data.Length };
            NriException.Check(Core.CreatePipelineCache(Raw, &desc, &handle), "CreatePipelineCache");
        }
        return new NriPipelineCache(this, handle);
    }

    public NriQueryPool CreateQueryPool(QueryType type, uint capacity)
    {
        QueryPool* handle = null;
        var desc = new QueryPoolDesc { queryType = type, capacity = capacity };
        NriException.Check(Core.CreateQueryPool(Raw, &desc, &handle), "CreateQueryPool");
        return new NriQueryPool(this, handle, type, capacity);
    }

    public NriDescriptor CreateSampler(in SamplerDesc desc)
    {
        Descriptor* handle = null;
        fixed (SamplerDesc* p = &desc) NriException.Check(Core.CreateSampler(Raw, p, &handle), "CreateSampler");
        return new NriDescriptor(this, handle, NriDescriptorKind.Sampler);
    }

    // ---------------------------------------------------------------- memory

    public NriMemory AllocateMemory(in AllocateMemoryDesc desc)
    {
        Memory* handle = null;
        fixed (AllocateMemoryDesc* p = &desc) NriException.Check(Core.AllocateMemory(Raw, p, &handle), "AllocateMemory");
        return new NriMemory(this, handle);
    }

    // ---------------------------------------------------------------- memory, D3D12 style

    /// <summary>Memory requirements for a buffer that does not exist yet. Requires <c>features.getMemoryDesc2</c>.</summary>
    public MemoryDesc GetBufferMemoryDesc(in BufferDesc desc, MemoryLocation location)
    {
        MemoryDesc memory;
        fixed (BufferDesc* p = &desc) Core.GetBufferMemoryDesc2(Raw, p, location, &memory);
        return memory;
    }

    /// <summary>Memory requirements for a texture that does not exist yet. Requires <c>features.getMemoryDesc2</c>.</summary>
    public MemoryDesc GetTextureMemoryDesc(in TextureDesc desc, MemoryLocation location)
    {
        MemoryDesc memory;
        fixed (TextureDesc* p = &desc) Core.GetTextureMemoryDesc2(Raw, p, location, &memory);
        return memory;
    }

    /// <summary>A buffer with its own memory, allocated through VMA or D3D12MA.</summary>
    public NriBuffer CreateCommittedBuffer(MemoryLocation location, in BufferDesc desc, float priority = 0)
    {
        Buffer* handle = null;
        fixed (BufferDesc* p = &desc) NriException.Check(Core.CreateCommittedBuffer(Raw, location, priority, p, &handle), "CreateCommittedBuffer");
        return new NriBuffer(this, handle);
    }

    /// <summary>A texture with its own memory, allocated through VMA or D3D12MA.</summary>
    public NriTexture CreateCommittedTexture(MemoryLocation location, in TextureDesc desc, float priority = 0)
    {
        Texture* handle = null;
        fixed (TextureDesc* p = &desc) NriException.Check(Core.CreateCommittedTexture(Raw, location, priority, p, &handle), "CreateCommittedTexture");
        return new NriTexture(this, handle);
    }

    /// <summary>
    /// A committed buffer in <see cref="MemoryLocation.DEVICE"/> with a dedicated, exportable allocation
    /// (<c>BufferDesc::shared</c>; needs <c>Desc.features.sharedResources</c>): Vulkan
    /// opaque handle, D3D12 <c>D3D12_HEAP_FLAG_SHARED</c>. Export it with <see cref="NriBuffer.GetSharedHandle"/>;
    /// everything else about it is an ordinary <see cref="NriBuffer"/>. Throws
    /// <see cref="NriUnsupportedException"/> where Vulkan cannot export a buffer of that usage.
    /// </summary>
    public NriBuffer CreateSharedBuffer(in BufferDesc desc, float priority = 0)
    {
        var shared = desc;
        shared.shared = 1;
        return CreateCommittedBuffer(MemoryLocation.DEVICE, in shared, priority);
    }

    /// <summary>
    /// A committed texture in <see cref="MemoryLocation.DEVICE"/> with a dedicated, exportable
    /// allocation (<c>TextureDesc::shared</c>; needs <c>Desc.features.sharedResources</c>):
    /// Vulkan opaque handle, D3D12 <c>D3D12_HEAP_FLAG_SHARED</c>. Export it with
    /// <see cref="NriTexture.GetSharedHandle"/>; everything else about it is an ordinary <see cref="NriTexture"/>.
    /// Throws <see cref="NriUnsupportedException"/> where Vulkan cannot export an image of that format,
    /// usage, size or sample count.
    /// </summary>
    public NriTexture CreateSharedTexture(in TextureDesc desc, float priority = 0)
    {
        var shared = desc;
        shared.shared = 1;
        return CreateCommittedTexture(MemoryLocation.DEVICE, in shared, priority);
    }

    /// <summary>A buffer placed into existing memory at an offset; the memory refuses disposal until the buffer is disposed.</summary>
    public NriBuffer CreatePlacedBuffer(NriMemory memory, ulong offset, in BufferDesc desc)
    {
        Buffer* handle = null;
        fixed (BufferDesc* p = &desc) NriException.Check(Core.CreatePlacedBuffer(Raw, memory.Live, offset, p, &handle), "CreatePlacedBuffer");
        var buffer = new NriBuffer(this, handle);
        buffer.BoundTo(memory);
        return buffer;
    }

    /// <summary>A texture placed into existing memory at an offset; the memory refuses disposal until the texture is disposed.</summary>
    public NriTexture CreatePlacedTexture(NriMemory memory, ulong offset, in TextureDesc desc)
    {
        Texture* handle = null;
        fixed (TextureDesc* p = &desc) NriException.Check(Core.CreatePlacedTexture(Raw, memory.Live, offset, p, &handle), "CreatePlacedTexture");
        var texture = new NriTexture(this, handle);
        texture.BoundTo(memory);
        return texture;
    }

    // ---------------------------------------------------------------- helper

    /// <summary>
    /// <c>nriGetSupportedDepthFormat</c>: the first depth format with <c>DEPTH_STENCIL_ATTACHMENT</c>
    /// support of at least <paramref name="minBits"/> bits, with stencil when <paramref name="stencil"/>
    /// (D16, D24S8, D32, D32S8 in that order).
    /// </summary>
    public Format GetSupportedDepthFormat(uint minBits, bool stencil)
    {
        fixed (CoreInterface* core = &_core) return NriApi.nriGetSupportedDepthFormat(core, Raw, minBits, Bool(stencil));
    }

    /// <summary>The OS-reported video memory budget and current usage for a location.</summary>
    public VideoMemoryInfo QueryVideoMemoryInfo(MemoryLocation location)
    {
        VideoMemoryInfo info;
        NriException.Check(Helper.QueryVideoMemoryInfo(Raw, location, &info), "QueryVideoMemoryInfo");
        return info;
    }
}
