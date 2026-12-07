// Split barrier tests (SplitBarrierTests): writes a pattern into a storage texture, each texel from
// its coordinates: (x mod 256, y mod 256, 128, 255) as RGBA8_UNORM.
// Binding: descriptor set 0 (register space 0), range 0 = one STORAGE_TEXTURE at u0.
// Compiled to SPIR-V and DXIL by tools/compile-test-shaders.ps1.

[[vk::binding(0, 0)]] [[vk::image_format("rgba8")]] RWTexture2D<float4> Output : register(u0, space0);

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    Output[id.xy] = float4((id.x & 255) / 255.0, (id.y & 255) / 255.0, 128.0 / 255.0, 1.0);
}
