// ComputePipelineDesc::waveLaneNum: one dispatch of one 64-thread group; thread 0 writes the wave
// size it ran with (WaveGetLaneCount), which the test compares with the size it asked for.
// Binding: descriptor set 0 (register space 0), range 0 = one STORAGE_STRUCTURED_BUFFER at u0.
// Vulkan binding 0 in set 0 matches a device created with all-zero VKBindingOffsets.
// Compiled to SPIR-V and DXIL by tools/compile-test-shaders.ps1.

[[vk::binding(0, 0)]] RWStructuredBuffer<uint> Output : register(u0, space0);

[numthreads(64, 1, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (id.x == 0)
        Output[0] = WaveGetLaneCount();
}
