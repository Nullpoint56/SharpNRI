// Write-after-read ordering (ExecutionDependencyTests): each thread spins on a linear congruential
// generator for Source's last word of iterations, then reads its own word of Source and writes it,
// xor the generator's value, to Result. The test overwrites Source with a copy or a storage clear after an
// execution-only barrier; a write that overtakes the reads shows as Result words that are the
// generator's value alone.
// Binding: descriptor set 0 (register space 0), range 0 = a STORAGE_BUFFER (R32_UINT) at u0, range 1 = a
// STORAGE_STRUCTURED_BUFFER at u1. The test also clears Source through its range.
// Compiled to SPIR-V and DXIL by tools/compile-test-shaders.ps1.

[[vk::binding(0, 0)]] RWBuffer<uint> Source : register(u0, space0);
[[vk::binding(1, 0)]] RWStructuredBuffer<uint> Result : register(u1, space0);

[numthreads(64, 1, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    uint count;
    Source.GetDimensions(count);
    uint iterations = Source[count - 1];

    uint x = id.x;
    for (uint i = 0; i < iterations; i++)
        x = x * 1664525u + 1013904223u;

    Result[id.x] = Source[id.x] ^ x;
}
