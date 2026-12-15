// Execution-only barriers: a global or buffer barrier whose sides name stages and access NONE, Vulkan's
// execution dependency, which is all a write after a read needs. D3D12 has no access value for "no
// memory dependency, but order the work": D3D12_BARRIER_ACCESS_NO_ACCESS means the resource is not
// accessed before (or after) the barrier in the same ExecuteCommandLists scope (the enhanced barriers
// specification, D3D12_BARRIER_ACCESS_NO_ACCESS), so a driver may skip the wait. NRI records such a
// texture side as COMMON access with the stages' sync (48a14c3; D3D12DebugLayerTests); global and
// buffer sides went to NO_ACCESS before NRI #339. AGENTS.md: Barriers.

using System.Runtime.InteropServices;
using SharpNRI.Native;
using SharpNRI.Testing;
using Xunit;
using static SharpNRI.Tests.GpuWork;

namespace SharpNRI.Tests;

public sealed class ExecutionDependencyTests
{
    private const uint Pattern = 0xC0FFEE00u;
    private const int Attempts = 8;

    public enum Kind { Global, Buffer }

    public enum Write { Copy, Clear }

    public static TheoryData<Backend, Kind, Write> Cases
    {
        get
        {
            var data = new TheoryData<Backend, Kind, Write>();
            foreach (var api in NriTestDevice.GpuBackends)
                foreach (var kind in Enum.GetValues<Kind>())
                    foreach (var write in Enum.GetValues<Write>())
                        data.Add(new Backend(api), kind, write);
            return data;
        }
    }

    private static uint Lcg(uint seed, uint iterations)
    {
        var x = seed;
        for (var i = 0u; i < iterations; i++) x = x * 1664525u + 1013904223u;
        return x;
    }

    /// <summary>
    /// A write after a read, ordered by an execution-only barrier. One command buffer: a copy fills
    /// Source with a pattern; a dispatch (Shaders/WriteAfterRead.hlsl) spins in every thread, then
    /// reads its word of Source and writes it, xor the spin's value, to Result; the barrier under
    /// test, {NONE, COMPUTE_SHADER} -> {NONE, COPY or CLEAR_STORAGE}, global or on Source; zeros
    /// over Source, by a copy or a storage clear; then Result is read back. Every word must be the
    /// pattern's: a write that overtook a read leaves the spin's value alone. Repeated up to eight times. On D3D12 without the fix the
    /// barrier was NO_ACCESS on both sides, and NVIDIA's driver let the copy run while the dispatch
    /// still read (the debug layer says nothing).
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void An_execution_only_barrier_orders_a_write_after_the_shader_reads_it_overwrites(Backend backend, Kind kind, Write write)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var software = device.Desc.adapterDesc.architecture == SharpNRI.Native.Architecture.SOFTWARE;
        var groups = software ? 16u : 4096u;
        var iterations = software ? 64u : 4096u;
        var count = groups * 64;
        var sourceSize = (ulong)(count + 1) * sizeof(uint);
        var resultSize = (ulong)count * sizeof(uint);

        using var layout = device.CreatePipelineLayout(new NriPipelineLayoutDesc
        {
            DescriptorSets =
            [
                new NriDescriptorSetDesc(0,
                [
                    new DescriptorRangeDesc { baseRegisterIndex = 0, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_BUFFER, shaderStages = StageBits.COMPUTE_SHADER },
                    new DescriptorRangeDesc { baseRegisterIndex = 1, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_STRUCTURED_BUFFER, shaderStages = StageBits.COMPUTE_SHADER },
                ]),
            ],
            ShaderStages = StageBits.COMPUTE_SHADER,
        });
        using var pipeline = device.CreateComputePipeline(new NriComputePipelineDesc
        {
            PipelineLayout = layout,
            Shader = new NriShaderDesc(StageBits.COMPUTE_SHADER, PipelineTests.Bytecode(device, "WriteAfterRead.cs"), "main"),
        });
        using var pool = device.CreateDescriptorPool(new DescriptorPoolDesc { descriptorSetMaxNum = 1, storageBufferMaxNum = 1, storageStructuredBufferMaxNum = 1 });
        using var source = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = sourceSize, usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
        using var result = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = resultSize, structureStride = sizeof(uint), usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
        using var sourceView = source.CreateView(BufferView.STORAGE_BUFFER, 0, NriApi.WHOLE_SIZE, Format.R32_UINT);
        using var resultView = result.CreateView(BufferView.STORAGE_STRUCTURED_BUFFER, structureStride: sizeof(uint));
        using var upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = sourceSize });
        using var zeros = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = resultSize });
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = resultSize });

        var words = MemoryMarshal.Cast<byte, uint>(upload.Map());
        for (var i = 0u; i < count; i++) words[(int)i] = Pattern + i;
        words[(int)count] = iterations;
        upload.Unmap();
        zeros.Map().Clear();
        zeros.Unmap();

        var set = pool.AllocateDescriptorSet(layout, 0);
        set.Update(0, 0, sourceView);
        set.Update(1, 0, resultView);

        var computeRead = new AccessStage { access = AccessBits.NONE, stages = StageBits.COMPUTE_SHADER };
        var overwrite = new AccessStage { access = AccessBits.NONE, stages = write == Write.Copy ? StageBits.COPY : StageBits.CLEAR_STORAGE };
        var expected = new uint[count];
        for (var i = 0u; i < count; i++) expected[i] = (Pattern + i) ^ Lcg(i, iterations);

        var overtaken = 0;
        var attempts = 0;
        for (; attempts < Attempts && overtaken == 0; attempts++)
        {
            Run(device, cmd =>
            {
                cmd.Barrier([], [new NriBufferBarrier(source, Nothing, CopyDestination), new NriBufferBarrier(result, Nothing, ComputeStorage)], []);
                cmd.CopyBuffer(source, 0, upload, 0, sourceSize);
                cmd.Barrier(new NriBufferBarrier(source, CopyDestination, ComputeStorage));
                cmd.SetPipelineLayout(BindPoint.COMPUTE, layout);
                cmd.SetPipeline(pipeline);
                cmd.SetDescriptorSet(0, set, BindPoint.COMPUTE);
                cmd.Dispatch(groups);
                if (kind == Kind.Global)
                    cmd.Barrier(new GlobalBarrierDesc { before = computeRead, after = overwrite });
                else
                    cmd.Barrier(new NriBufferBarrier(source, computeRead, overwrite));
                if (write == Write.Copy)
                    cmd.CopyBuffer(source, 0, zeros, 0, resultSize);
                else
                    cmd.ClearStorage(sourceView, default, 0, 0, 0);
                cmd.Barrier(new NriBufferBarrier(result, ComputeStorage, CopySource));
                cmd.CopyBuffer(readback, 0, result, 0, resultSize);
            }, pool);

            var read = MemoryMarshal.Cast<byte, uint>(readback.Map());
            for (var i = 0; i < count; i++)
                if (read[i] != expected[i]) overtaken++;
            readback.Unmap();
        }

        Record($"{backend}, {kind} barrier, {write}: {groups} groups x 64 threads, {iterations} iterations; {attempts} attempt(s), {overtaken} word(s) read after the write overwrote them");
        Assert.True(overtaken == 0, $"{overtaken} of {count} words were read after the {write.ToString().ToLowerInvariant()} that the {kind.ToString().ToLowerInvariant()} barrier orders after the reads");
        Assert.DoesNotContain(messages, m => m.IsError);
    }

    /// <summary>The stages an execution-only side is measured with: each single one (video stages need a video queue) and the clear with others.</summary>
    private static readonly StageBits[] Stages =
    [
        StageBits.INDEX_INPUT, StageBits.VERTEX_SHADER, StageBits.FRAGMENT_SHADER, StageBits.DEPTH_STENCIL_ATTACHMENT, StageBits.COLOR_ATTACHMENT,
        StageBits.COMPUTE_SHADER, StageBits.RAYGEN_SHADER, StageBits.ACCELERATION_STRUCTURE, StageBits.RESOLVE, StageBits.COPY,
        StageBits.CLEAR_STORAGE, StageBits.INDIRECT, StageBits.HOST, StageBits.ALL,
        StageBits.COPY | StageBits.CLEAR_STORAGE, StageBits.COMPUTE_SHADER | StageBits.CLEAR_STORAGE, StageBits.ALL_SHADERS | StageBits.CLEAR_STORAGE,
    ];

    /// <summary>
    /// Execution-only sides record clean under NRI validation and the graphics API's layer, for each
    /// single stage on either side of a global barrier and of a buffer barrier on a storage buffer
    /// (the other side {NONE, COMPUTE_SHADER}), and (with ray tracing) a buffer barrier on a buffer
    /// that holds acceleration structures. Without the fix D3D12 refused the clear's sync with
    /// NO_ACCESS ([1331]), and refuses it with COMMON too ([1331] "SyncAfter bits
    /// D3D12_BARRIER_SYNC_CLEAR_UNORDERED_ACCESS_VIEW are incompatible with AccessAfter bits
    /// D3D12_BARRIER_ACCESS_COMMON", Agility 1.620), although the enhanced barriers specification
    /// lists COMMON as compatible with any sync. Nothing is submitted; every shape is recorded and
    /// the failures are reported together. D3D12 skips without the debug layer, which is the oracle.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Execution_only_global_and_buffer_barriers_record_clean(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        if (backend.Api == GraphicsAPI.D3D12)
        {
            var noDebugLayer = D3D12DebugLayerTests.NoDebugLayer(device);
            Assert.SkipWhen(noDebugLayer is not null, noDebugLayer ?? "");
        }

        static AccessStage Only(StageBits stages) => new() { access = AccessBits.NONE, stages = stages };
        var compute = Only(StageBits.COMPUTE_SHADER);
        using var storage = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = 256, structureStride = sizeof(uint), usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
        var shapes = new List<(string Name, Action<NriCommandBuffer> Record)>();
        foreach (var stage in Stages)
        {
            if ((stage & (StageBits.RAYGEN_SHADER | StageBits.ACCELERATION_STRUCTURE)) != 0 && stage != StageBits.ALL && device.Desc.tiers.rayTracing == 0) continue;
            shapes.Add(($"global {{NONE, COMPUTE_SHADER}} -> {{NONE, {stage}}}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = compute, after = Only(stage) })));
            shapes.Add(($"global {{NONE, {stage}}} -> {{NONE, COMPUTE_SHADER}}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = Only(stage), after = compute })));
            shapes.Add(($"buffer {{NONE, COMPUTE_SHADER}} -> {{NONE, {stage}}}", cmd => cmd.Barrier(new NriBufferBarrier(storage, compute, Only(stage)))));
            shapes.Add(($"buffer {{NONE, {stage}}} -> {{NONE, COMPUTE_SHADER}}", cmd => cmd.Barrier(new NriBufferBarrier(storage, Only(stage), compute))));
        }
        // One side execution-only, the other naming a real access: a read before a storage write, a storage write before a copy
        var storageWrite = new AccessStage { access = AccessBits.SHADER_RESOURCE_STORAGE, stages = StageBits.COMPUTE_SHADER };
        var copyRead = new AccessStage { access = AccessBits.COPY_SOURCE, stages = StageBits.COPY };
        shapes.Add(("global {NONE, COMPUTE_SHADER} -> {SHADER_RESOURCE_STORAGE, COMPUTE_SHADER}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = compute, after = storageWrite })));
        shapes.Add(("global {SHADER_RESOURCE_STORAGE, COMPUTE_SHADER} -> {NONE, COPY}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = storageWrite, after = Only(StageBits.COPY) })));
        shapes.Add(("global {COPY_SOURCE, COPY} -> {NONE, CLEAR_STORAGE}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = copyRead, after = Only(StageBits.CLEAR_STORAGE) })));
        shapes.Add(("global {NONE, COMPUTE_SHADER} -> {CLEAR_STORAGE, CLEAR_STORAGE}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = compute, after = new AccessStage { access = AccessBits.CLEAR_STORAGE, stages = StageBits.CLEAR_STORAGE } })));
        shapes.Add(("global {NONE, COPY} -> {COPY_DESTINATION, COPY}", cmd => cmd.Barrier(new GlobalBarrierDesc { before = Only(StageBits.COPY), after = CopyDestination })));
        shapes.Add(("buffer {NONE, COMPUTE_SHADER} -> {SHADER_RESOURCE_STORAGE, COMPUTE_SHADER}", cmd => cmd.Barrier(new NriBufferBarrier(storage, compute, storageWrite))));
        shapes.Add(("buffer {SHADER_RESOURCE_STORAGE, COMPUTE_SHADER} -> {NONE, CLEAR_STORAGE}", cmd => cmd.Barrier(new NriBufferBarrier(storage, storageWrite, Only(StageBits.CLEAR_STORAGE)))));
        using var accelerationStructures = device.Desc.tiers.rayTracing != 0
            ? device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = 64 * 1024, usage = BufferUsageBits.ACCELERATION_STRUCTURE_STORAGE })
            : default;
        if (accelerationStructures.IsValid)
            shapes.Add(("acceleration structure buffer {NONE, ACCELERATION_STRUCTURE} -> {NONE, RAY_TRACING_SHADERS | COMPUTE_SHADER}",
                cmd => cmd.Barrier(new NriBufferBarrier(accelerationStructures, Only(StageBits.ACCELERATION_STRUCTURE), Only(StageBits.RAY_TRACING_SHADERS | StageBits.COMPUTE_SHADER)))));
        else
            Record($"{backend}: tiers.rayTracing is 0, no ray tracing shapes");

        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var allocator = queue.CreateCommandAllocator();
        var failures = new List<string>();
        foreach (var (name, record) in shapes)
        {
            using var commandBuffer = allocator.CreateCommandBuffer();
            var start = messages.Count;
            commandBuffer.Begin();
            record(commandBuffer);
            var end = Xunit.Record.Exception(commandBuffer.End);
            var errors = messages.Skip(start).Where(m => m.IsError).Select(m => m.Text).ToList();
            if (end is not null) errors.Add("End threw " + end.Message);
            Record($"{backend}, {name}: {(errors.Count == 0 ? "clean" : string.Join(" | ", errors))}");
            if (errors.Count != 0) failures.Add($"{name}: {errors[0]}");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} of {shapes.Count} shapes refused: " + string.Join(" || ", failures));
    }
}
