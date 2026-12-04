float Deepen(float ao)
{
    return max(pow(saturate(ao), STRENGTH), FLOOR);
}

#if MODE == 2

SamplerState mapSampler : register(s2);
SamplerState geomMapSampler : register(s3);
Texture2D mapTexture : register(t2);
Texture2D geomMapTexture : register(t3);

float4 main(float4 pos : SV_Position, float2 uv0 : TEXCOORD0, float4 uv1 : TEXCOORD1, float4 uv2 : TEXCOORD2) : SV_Target
{
    float2 a = mapTexture.Sample(mapSampler, uv1.xy).xy;
    float2 b = mapTexture.Sample(mapSampler, uv1.zw).xy;
    float2 c = mapTexture.Sample(mapSampler, uv2.xy).xy;
    float2 d = mapTexture.Sample(mapSampler, uv2.zw).xy;
    float2 geom = geomMapTexture.Sample(geomMapSampler, uv0).xy;

    float4 ao4 = float4(a.x, b.x, c.x, d.x);
    float4 depth4 = float4(a.y, b.y, c.y, d.y) - geom.x;
    float4 same = (abs(depth4) < 0.0008) ? 1.0 : 0.0;

    float count = dot(same, 1.0);
    float average = dot(ao4, same) / count;

    float2 center = mapTexture.Sample(mapSampler, uv0).zw;
    float ao = (0.00004 < count * abs(center.y - geom.x)) ? average : center.x;

    ao = Deepen(ao);
    return float4((1 - geom.y) * ao + geom.y, (1 - geom.y) * ao + geom.y, (1 - geom.y) * ao + geom.y, 1);
}

#else

cbuffer CB0 : register(b0) { float4 cb0[19]; }
cbuffer CB1 : register(b1) { float4 cb1[13]; }

SamplerState sampler0 : register(s0);
SamplerState randMapSampler : register(s1);
SamplerState sampler3 : register(s3);
Texture2D<float> aoIn : register(t0);
Texture2D randMapTexture : register(t1);
Texture2D<float> depthIn : register(t3);

float3 MultiBounce(float ao, float3 albedo)
{
    float3 a = albedo * 2.0404 - 0.3324;
    float3 b = albedo * -4.7951 + 0.6417;
    float3 c = albedo * 2.7552 + 0.6903;
    return max(((a * ao + b) * ao + c) * ao, ao);
}

float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target
{
    float2 p = min(uv, cb1[12].xy);
    float4 albedo = randMapTexture.Sample(randMapSampler, p);

#if MODE == 1
    if (albedo.w < 0.5)
        return float4(max(albedo.xyz * 2.0404 - 0.3324 + albedo.xyz * -4.7951 + albedo.xyz * 2.7552 + 1.332, 1.0), 0);
#endif

    float center = aoIn.SampleLevel(sampler0, p, 0);
    float average = dot(aoIn.Gather(sampler0, p), 0.25);
    float ao = (average - center) * 0.25 + center;
    ao = Deepen(ao);

    float depth = depthIn.SampleLevel(sampler3, p, 0);
    float viewZ = cb1[2].y / (depth + cb1[2].x);
    float2 d = p - 0.5;
    float ray = sqrt(dot(d, d) * 0.5 + 1);
    float fade = 1 - saturate(exp(cb0[18].z * (viewZ * ray) + cb0[18].x) - cb0[18].w);
    ao = fade * (1 - ao) + ao;

    return float4(MultiBounce(ao, albedo.xyz), 0);
}

#endif
