// Shader record test: the RayPipeline.hlsl scene, where every shader answers with the constants of the
// shader binding table record it was reached through. Columns alternate between two miss records and
// rows between two hit records of the same shader groups, so a record's data, its stride and the
// table's offsets all show in the output. Compiled by tools/compile-test-shaders.ps1.

[[vk::binding(0, 0)]] RaytracingAccelerationStructure gTlas : register(t0, space0);
[[vk::binding(1, 0)]] RWStructuredBuffer<uint> gHits : register(u1, space0);

struct Record
{
    uint value;
    uint unused0, unused1, unused2; // 20 bytes: more than the padding after a 32-byte identifier could hide
    uint scale;
};

[[vk::shader_record_ext]] ConstantBuffer<Record> gRecord : register(b0, space7);

struct Payload
{
    uint value;
};

[shader("raygeneration")]
void rayGen()
{
    uint2 id = DispatchRaysIndex().xy;
    float2 uv = ((float2)id + 0.5) / 16.0 * 2.0 - 1.0;

    RayDesc ray;
    ray.Origin = float3(uv.x, uv.y, 0.0);
    ray.Direction = float3(0.0, 0.0, 1.0);
    ray.TMin = 0.0;
    ray.TMax = 10.0;

    Payload payload;
    payload.value = 0;
    TraceRay(gTlas, RAY_FLAG_NONE, 0xFF, id.y & 1, 1, id.x & 1, ray, payload);

    gHits[id.y * 16 + id.x] = payload.value * gRecord.scale + gRecord.value;
}

[shader("miss")]
void miss(inout Payload payload)
{
    payload.value = gRecord.value * gRecord.scale;
}

[shader("closesthit")]
void closestHit(inout Payload payload, in BuiltInTriangleIntersectionAttributes attributes)
{
    payload.value = gRecord.value * gRecord.scale;
}
