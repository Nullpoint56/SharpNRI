// Split barriers (NRISplitBarrier.h, patch 0057 on next): a barrier begun after the work that
// produces and ended before the work that consumes, so the GPU can resolve it while the work
// recorded in between runs. D3D12: the barrier twice, with D3D12_BARRIER_SYNC_SPLIT on the inner
// sides; Vulkan: vkCmdSetEvent2, then vkCmdWaitEvents2 and vkCmdResetEvent2. AGENTS.md: Barriers.

using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpNRI.Native;
using Xunit;
using static SharpNRI.Tests.GpuWork;

namespace SharpNRI.Tests;

public sealed class SplitBarrierTests
{
    private const ushort Size = 256;
    private const uint Pattern = 0xC0FFEE00u;
    private const uint SpinGroups = 4096;

    private static readonly AccessLayoutStage StorageWrite = new() { access = AccessBits.SHADER_RESOURCE_STORAGE, layout = Layout.SHADER_RESOURCE_STORAGE, stages = StageBits.COMPUTE_SHADER };

    private static NriSplitBarrierExtension Require(NriDevice device, Backend backend)
    {
        var extension = device.TrySplitBarrier;
        Assert.SkipWhen(extension is null, $"{backend}: nriGetInterface(SplitBarrierInterface) is UNSUPPORTED");
        return extension!;
    }

    /// <summary>The compute pipelines the tests use: a texture fill (Shaders/FillTexture.hlsl), a buffer fill (Fill.hlsl) and a spin (WriteAfterRead.hlsl).</summary>
    private sealed class Kit : IDisposable
    {
        public readonly NriPipelineLayout TextureLayout, BufferLayout, SpinLayout;
        public readonly NriPipeline FillTexture, FillBuffer, Spin;
        public readonly NriDescriptorPool Pool;

        public Kit(NriDevice device)
        {
            static NriPipelineLayoutDesc Layout(params DescriptorRangeDesc[] ranges) => new()
            {
                DescriptorSets = [new NriDescriptorSetDesc(0, ranges)],
                ShaderStages = StageBits.COMPUTE_SHADER,
            };
            NriPipeline Pipeline(NriPipelineLayout layout, string shader) => device.CreateComputePipeline(new NriComputePipelineDesc
            {
                PipelineLayout = layout,
                Shader = new NriShaderDesc(StageBits.COMPUTE_SHADER, PipelineTests.Bytecode(device, shader), "main"),
            });
            TextureLayout = device.CreatePipelineLayout(Layout(new DescriptorRangeDesc { baseRegisterIndex = 0, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_TEXTURE, shaderStages = StageBits.COMPUTE_SHADER }));
            BufferLayout = device.CreatePipelineLayout(Layout(new DescriptorRangeDesc { baseRegisterIndex = 0, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_STRUCTURED_BUFFER, shaderStages = StageBits.COMPUTE_SHADER }));
            SpinLayout = device.CreatePipelineLayout(Layout(
                new DescriptorRangeDesc { baseRegisterIndex = 0, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_BUFFER, shaderStages = StageBits.COMPUTE_SHADER },
                new DescriptorRangeDesc { baseRegisterIndex = 1, descriptorNum = 1, descriptorType = DescriptorType.STORAGE_STRUCTURED_BUFFER, shaderStages = StageBits.COMPUTE_SHADER }));
            FillTexture = Pipeline(TextureLayout, "FillTexture.cs");
            FillBuffer = Pipeline(BufferLayout, "Fill.cs");
            Spin = Pipeline(SpinLayout, "WriteAfterRead.cs");
            Pool = device.CreateDescriptorPool(new DescriptorPoolDesc { descriptorSetMaxNum = 3, storageTextureMaxNum = 1, storageBufferMaxNum = 1, storageStructuredBufferMaxNum = 2 });
        }

        public void Dispose()
        {
            Spin.Dispose(); FillBuffer.Dispose(); FillTexture.Dispose();
            SpinLayout.Dispose(); BufferLayout.Dispose(); TextureLayout.Dispose();
            Pool.Dispose();
        }
    }

    /// <summary>Buffers for the spin: Source (typed, last word = iterations) and Result.</summary>
    private sealed class SpinWork : IDisposable
    {
        public readonly NriBuffer Source, Result, Upload;
        public readonly NriDescriptor SourceView, ResultView;
        public readonly NriDescriptorSet Set;
        public readonly uint Groups;

        public SpinWork(NriDevice device, Kit kit, uint groups, uint iterations)
        {
            Groups = groups;
            var count = groups * 64;
            Source = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = (count + 1) * 4ul, usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
            Result = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = count * 4ul, structureStride = 4, usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
            Upload = device.CreateCommittedBuffer(MemoryLocation.HOST_UPLOAD, new BufferDesc { size = (count + 1) * 4ul });
            var words = MemoryMarshal.Cast<byte, uint>(Upload.Map());
            words.Clear();
            words[(int)count] = iterations;
            Upload.Unmap();
            SourceView = Source.CreateView(BufferView.STORAGE_BUFFER, 0, NriApi.WHOLE_SIZE, Format.R32_UINT);
            ResultView = Result.CreateView(BufferView.STORAGE_STRUCTURED_BUFFER, structureStride: 4);
            Set = kit.Pool.AllocateDescriptorSet(kit.SpinLayout, 0);
            Set.Update(0, 0, SourceView);
            Set.Update(1, 0, ResultView);
        }

        /// <summary>Upload the iterations, then make both buffers storage (whole barriers).</summary>
        public void Prepare(NriCommandBuffer cmd)
        {
            cmd.Barrier([], [new NriBufferBarrier(Source, Nothing, CopyDestination), new NriBufferBarrier(Result, Nothing, ComputeStorage)], []);
            cmd.CopyBuffer(Source, 0, Upload, 0, NriApi.WHOLE_SIZE);
            cmd.Barrier(new NriBufferBarrier(Source, CopyDestination, ComputeStorage));
        }

        public void Dispatch(NriCommandBuffer cmd, Kit kit)
        {
            cmd.SetPipelineLayout(BindPoint.COMPUTE, kit.SpinLayout);
            cmd.SetPipeline(kit.Spin);
            cmd.SetDescriptorSet(0, Set, BindPoint.COMPUTE);
            cmd.Dispatch(Groups);
        }

        public void Dispose()
        {
            ResultView.Dispose(); SourceView.Dispose();
            Upload.Dispose(); Result.Dispose(); Source.Dispose();
        }
    }

    /// <summary>
    /// A split barrier orders a write before a read with independent work in between, on a texture
    /// (storage write to copy source, a layout transition) and then, with the same NriSplitBarrier
    /// reused in the same command buffer after a full execution dependency, on a buffer (storage write to copy
    /// source) with a global barrier beside it. Every texel and
    /// word read back is the producer's, and NRI validation and the graphics API's layer report
    /// nothing (on D3D12 with the debug layer, on Vulkan with the Khronos layer).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void A_split_barrier_orders_a_write_before_a_read_with_work_in_between_and_is_reusable(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var extension = Require(device, backend);
        using var kit = new Kit(device);
        using var spin = new SpinWork(device, kit, groups: 64, iterations: 256);
        using var split = extension.Create();

        using var texture = device.CreateCommittedTexture(MemoryLocation.DEVICE, new TextureDesc
        {
            type = TextureType.TEXTURE_2D, format = Format.RGBA8_UNORM, width = Size, height = Size, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1,
            usage = TextureUsageBits.SHADER_RESOURCE_STORAGE,
        });
        using var storageView = texture.CreateView(TextureView.STORAGE_TEXTURE, Format.RGBA8_UNORM);
        const ulong bufferSize = 64 * sizeof(uint);
        using var buffer = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = bufferSize, structureStride = sizeof(uint), usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
        using var bufferView = buffer.CreateView(BufferView.STORAGE_STRUCTURED_BUFFER, structureStride: sizeof(uint));
        var rowPitch = (uint)Align(Size * 4u, device.Desc.memoryAlignment.uploadBufferTextureRow);
        var slicePitch = (uint)Align(rowPitch * Size, device.Desc.memoryAlignment.uploadBufferTextureSlice);
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = slicePitch + bufferSize });

        var textureSet = kit.Pool.AllocateDescriptorSet(kit.TextureLayout, 0);
        textureSet.Update(0, 0, storageView);
        var bufferSet = kit.Pool.AllocateDescriptorSet(kit.BufferLayout, 0);
        bufferSet.Update(0, 0, bufferView);

        var textureSplit = new NriTextureBarrier(texture, StorageWrite, TextureCopySource);
        var bufferSplit = new NriBufferBarrier(buffer, ComputeStorage, CopySource);
        GlobalBarrierDesc[] globalSplit = [new() { before = new AccessStage { access = AccessBits.SHADER_RESOURCE_STORAGE, stages = StageBits.COMPUTE_SHADER }, after = new AccessStage { access = AccessBits.COPY_SOURCE, stages = StageBits.COPY } }];

        int created;
        lock (messages) created = messages.Count;
        Run(device, cmd =>
        {
            spin.Prepare(cmd);
            cmd.Barrier([], [new NriBufferBarrier(buffer, Nothing, ComputeStorage)], [new NriTextureBarrier(texture, Undefined, StorageWrite)]);

            // Texture: fill, begin, independent work, end, read
            cmd.SetPipelineLayout(BindPoint.COMPUTE, kit.TextureLayout);
            cmd.SetPipeline(kit.FillTexture);
            cmd.SetDescriptorSet(0, textureSet, BindPoint.COMPUTE);
            cmd.Dispatch(Size / 8u, Size / 8u);
            extension.Begin(cmd, split, textureSplit);
            spin.Dispatch(cmd, kit);
            extension.End(cmd, split, textureSplit);
            cmd.ReadbackTextureToBuffer(readback, new TextureDataLayoutDesc { offset = 0, rowPitch = rowPitch, slicePitch = slicePitch }, texture,
                new TextureRegionDesc { x = 0, y = 0, z = 0, width = Size, height = Size, depth = 1, mipOffset = 0, layerOffset = 0, planes = PlaneBits.COLOR });

            // Reuse needs an execution dependency covering all stages between the uses (NRISplitBarrier.h); it also orders the spin's second write
            cmd.Barrier(new GlobalBarrierDesc { before = new AccessStage { access = AccessBits.NONE, stages = StageBits.ALL }, after = new AccessStage { access = AccessBits.NONE, stages = StageBits.ALL } });

            // Buffer, the same split barrier again, with a global barrier in it (D3D12 cannot split a global one: it happens whole at End)
            cmd.SetPipelineLayout(BindPoint.COMPUTE, kit.BufferLayout);
            cmd.SetPipeline(kit.FillBuffer);
            cmd.SetDescriptorSet(0, bufferSet, BindPoint.COMPUTE);
            cmd.Dispatch(1);
            extension.Begin(cmd, split, globalSplit, [bufferSplit], []);
            spin.Dispatch(cmd, kit);
            extension.End(cmd, split, globalSplit, [bufferSplit], []);
            cmd.CopyBuffer(readback, slicePitch, buffer, 0, bufferSize);
        }, kit.Pool);

        var mapped = readback.Map();
        var wrongTexels = 0;
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var p = mapped.Slice((int)(y * rowPitch + x * 4), 4);
                if (p[0] != (byte)x || p[1] != (byte)y || p[2] != 128 || p[3] != 255) wrongTexels++;
            }
        var words = MemoryMarshal.Cast<byte, uint>(mapped.Slice((int)slicePitch, (int)bufferSize)).ToArray();
        readback.Unmap();

        List<NriMessage> recorded;
        lock (messages) recorded = messages.Skip(created).ToList();
        foreach (var m in recorded) Record("message: " + m);
        Record($"{backend}: {wrongTexels} wrong texel(s) of {Size * Size}, buffer words {string.Join(", ", words.Take(3).Select(w => $"0x{w:X8}"))} ...");

        Assert.Equal(0, wrongTexels);
        for (var i = 0; i < words.Length; i++) Assert.Equal(Pattern + (uint)i, words[i]);
        Assert.DoesNotContain(recorded, m => m.IsError);
    }

    /// <summary>
    /// What NRI validation refuses: an end without a begin, a second begin before the end, an end in
    /// another command buffer, other barrier counts at the end than at the begin, an ownership
    /// transfer, a HOST stage (each draws an NRI error and records nothing), and a half still open when the
    /// command buffer ends (an NRI error at End).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void NRI_validation_refuses_unpaired_halves_and_ownership_transfers(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var extension = Require(device, backend);
        using var split = extension.Create();
        using var buffer = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = 256, usage = BufferUsageBits.SHADER_RESOURCE_STORAGE });
        var barrier = new NriBufferBarrier(buffer, ComputeStorage, CopySource);
        var queue = device.GetQueue(QueueType.GRAPHICS);
        using var firstAllocator = queue.CreateCommandAllocator();
        using var secondAllocator = queue.CreateCommandAllocator(); // D3D12: one allocator records one command buffer at a time
        using var first = firstAllocator.CreateCommandBuffer();
        using var second = secondAllocator.CreateCommandBuffer();

        string? Refusal(Action record)
        {
            int start;
            lock (messages) start = messages.Count;
            try { record(); } catch (NriException) { } // an open half may also make the native close fail
            lock (messages) return messages.Skip(start).FirstOrDefault(m => m.IsError).Text;
        }

        first.Begin();
        var endWithoutBegin = Refusal(() => extension.End(first, split, barrier));
        extension.Begin(first, split, barrier);
        var secondBegin = Refusal(() => extension.Begin(first, split, barrier));
        second.Begin();
        var endElsewhere = Refusal(() => extension.End(second, split, barrier));
        second.End();
        var mismatch = Refusal(() => extension.End(first, split, [], [barrier, barrier], []));
        extension.End(first, split, barrier);
        var transfer = Refusal(() => extension.Begin(first, split, new NriBufferBarrier(buffer, ComputeStorage, CopySource, queue, queue)));
        var host = Refusal(() => extension.Begin(first, split, new NriBufferBarrier(buffer, new AccessStage { access = AccessBits.HOST_WRITE, stages = StageBits.HOST }, CopySource)));
        extension.Begin(first, split, barrier);
        var openAtEnd = Refusal(first.End);

        Record($"{backend}: end without begin: {endWithoutBegin}");
        Record($"{backend}: second begin: {secondBegin}");
        Record($"{backend}: end in another command buffer: {endElsewhere}");
        Record($"{backend}: ownership transfer: {transfer}");
        Record($"{backend}: other barrier counts at the end: {mismatch}");
        Record($"{backend}: a host stage: {host}");
        Record($"{backend}: a half open when the command buffer ends: {openAtEnd}");
        Assert.Contains("is not begun in this command buffer", endWithoutBegin, StringComparison.Ordinal);
        Assert.Contains("is already begun", secondBegin, StringComparison.Ordinal);
        Assert.Contains("is not begun in this command buffer", endElsewhere, StringComparison.Ordinal);
        Assert.Contains("ownership transfers are not allowed in split barriers", transfer, StringComparison.Ordinal);
        Assert.Contains("must have the barrier counts of 'CmdBeginSplitBarrier'", mismatch, StringComparison.Ordinal);
        Assert.Contains("'StageBits::HOST' is not allowed in split barriers", host, StringComparison.Ordinal);
        Assert.Contains("'CmdBeginSplitBarrier' call(s) without 'CmdEndSplitBarrier'", openAtEnd, StringComparison.Ordinal);
    }

    private enum Placement { WholeAfterProducer, WholeBeforeConsumer, Split }

    /// <summary>
    /// The measurement: one producer (a 4096 x 4096 RGBA8 storage texture filled), one independent
    /// piece of work (a spin over buffers of its own), one consumer (the texture copied into a
    /// buffer), and the producer-to-consumer barrier (storage write to copy source, a layout
    /// transition) placed three ways: whole right after the producer (a graph that emits a barrier
    /// as soon as its producer is recorded: the independent work waits for it), whole right before
    /// the consumer (the independent work overlaps the producer, then everything drains), split
    /// (begun after the producer, ended before the consumer). GPU time between two timestamps,
    /// the median of 15 runs per placement, interleaved. Recorded, not asserted: a split barrier
    /// is a hint, and a driver may resolve it at the end like a whole one.
    /// </summary>
    [Theory]
    [MemberData(nameof(TestDevice.GpuBackends), MemberType = typeof(TestDevice))]
    public void Split_barrier_timing_against_whole_barriers_is_recorded(Backend backend)
    {
        TestDevice.RequireAvailable(backend);
        var messages = new List<NriMessage>();
        using var device = TestDevice.Create(backend.Api, messages);
        var extension = Require(device, backend);
        Assert.SkipWhen(device.Desc.features.timestamp == 0, $"{backend}: features.timestamp is false");
        Assert.SkipWhen(device.Desc.adapterDesc.architecture == SharpNRI.Native.Architecture.SOFTWARE, $"{backend}: a software adapter; timing it says nothing about a GPU");

        const ushort big = 4096;
        using var kit = new Kit(device);
        using var spin = new SpinWork(device, kit, SpinGroups, iterations: 2048);
        using var split = extension.Create();
        using var texture = device.CreateCommittedTexture(MemoryLocation.DEVICE, new TextureDesc
        {
            type = TextureType.TEXTURE_2D, format = Format.RGBA8_UNORM, width = big, height = big, depth = 1, mipNum = 1, layerNum = 1, sampleNum = 1,
            usage = TextureUsageBits.SHADER_RESOURCE_STORAGE,
        });
        using var storageView = texture.CreateView(TextureView.STORAGE_TEXTURE, Format.RGBA8_UNORM);
        var rowPitch = (uint)Align(big * 4u, device.Desc.memoryAlignment.uploadBufferTextureRow);
        var slicePitch = (uint)Align(rowPitch * big, device.Desc.memoryAlignment.uploadBufferTextureSlice);
        using var target = device.CreateCommittedBuffer(MemoryLocation.DEVICE, new BufferDesc { size = slicePitch });
        using var queries = device.CreateQueryPool(QueryType.TIMESTAMP, 2);
        using var readback = device.CreateCommittedBuffer(MemoryLocation.HOST_READBACK, new BufferDesc { size = 2 * queries.QuerySize });
        var textureSet = kit.Pool.AllocateDescriptorSet(kit.TextureLayout, 0);
        textureSet.Update(0, 0, storageView);
        var barrier = new NriTextureBarrier(texture, StorageWrite, TextureCopySource);

        double Measure(Placement placement)
        {
            Run(device, cmd =>
            {
                spin.Prepare(cmd);
                cmd.Barrier([], [new NriBufferBarrier(target, Nothing, CopyDestination)], [new NriTextureBarrier(texture, Undefined, StorageWrite)]);
                cmd.ResetQueries(queries, 0, 2);
                cmd.EndQuery(queries, 0);

                cmd.SetPipelineLayout(BindPoint.COMPUTE, kit.TextureLayout);
                cmd.SetPipeline(kit.FillTexture);
                cmd.SetDescriptorSet(0, textureSet, BindPoint.COMPUTE);
                cmd.Dispatch(big / 8, big / 8);
                if (placement == Placement.WholeAfterProducer) cmd.Barrier(barrier);
                if (placement == Placement.Split) extension.Begin(cmd, split, barrier);
                spin.Dispatch(cmd, kit);
                if (placement == Placement.WholeBeforeConsumer) cmd.Barrier(barrier);
                if (placement == Placement.Split) extension.End(cmd, split, barrier);
                cmd.ReadbackTextureToBuffer(target, new TextureDataLayoutDesc { offset = 0, rowPitch = rowPitch, slicePitch = slicePitch }, texture,
                    new TextureRegionDesc { x = 0, y = 0, z = 0, width = big, height = big, depth = 1, mipOffset = 0, layerOffset = 0, planes = PlaneBits.COLOR });

                cmd.EndQuery(queries, 1);
                cmd.CopyQueries(queries, 0, 2, readback, 0);
            }, kit.Pool);
            var ticks = MemoryMarshal.Cast<byte, ulong>(readback.Map()).ToArray();
            readback.Unmap();
            return (ticks[1] - ticks[0]) * 1e6 / device.Desc.other.timestampFrequencyHz; // microseconds
        }

        foreach (var p in Enum.GetValues<Placement>()) Measure(p); // warm-up: pipelines, residency
        var times = Enum.GetValues<Placement>().ToDictionary(p => p, _ => new List<double>());
        var clock = Stopwatch.StartNew();
        for (var run = 0; run < 15; run++)
            foreach (var p in Enum.GetValues<Placement>())
                times[p].Add(Measure(p));

        static double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
        foreach (var p in Enum.GetValues<Placement>())
            Record($"{backend}, {p}: median {Median(times[p]):F1} us (min {times[p].Min():F1}, max {times[p].Max():F1})");
        Record($"{backend}: {15 * 3} measured runs in {clock.Elapsed.TotalSeconds:F1} s");
        Assert.DoesNotContain(messages, m => m.IsError);
    }
}
