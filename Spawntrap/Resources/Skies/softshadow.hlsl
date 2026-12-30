cbuffer CB0 : register(b0) { float4 G[54]; };
Texture2D<float4> ShadowAtlasTexture : register(t1);
SamplerState ShadowAtlasSampler : register(s1);

float2 Spot(int i, float count)
{
    float s, c;
    sincos(i * 2.39996323, s, c);
    return float2(c, s) * sqrt(i / count);
}

float4 main(float4 pos : TEXCOORD0, float4 r0 : TEXCOORD1, float4 r1 : TEXCOORD2, float4 r2 : TEXCOORD3, float4 base : TEXCOORD4) : SV_Target
{
    float3 a = pos.xyz - G[46].xyz;
    float3 b = pos.xyz - G[47].xyz;
    float3 c = pos.xyz - G[48].xyz;
    float4 ball = dot(a, a) < G[46].w ? G[46] : dot(b, b) < G[47].w ? G[47] : dot(c, c) < G[48].w ? G[48] : G[49];

    float2 size;
    ShadowAtlasTexture.GetDimensions(size.x, size.y);
    float2 scale = float2(length(r0.xyz), length(r1.xyz));
    float2 uv = float2(dot(r0, pos), dot(r1, pos));
    float4 result = base;

    [branch]
    if (REACH * scale.x * size.x > 1.5 && G[53].x > 0.0)
    {
        float2 middle = float2(dot(r0.xyz, ball.xyz) + r0.w, dot(r1.xyz, ball.xyz) + r1.w);
        float2 half2 = max((sqrt(max(ball.w, 0.0)) * scale) - (2.0 / size), 0.0);
        float2 low = min(middle - half2, uv);
        float2 high = max(middle + half2, uv);

        float warp = max(G[52].w, 0.01);
        float perStud = 2.0 * length(r2.xyz) * warp;
        float t = exp(-warp * ((dot(r2, pos) * 2.0) - 1.0));
        float floorVar = warp * G[53].y * t;
        floorVar = max(floorVar * floorVar, 1e-7 * t * t);

        float total = 0.0;
        float heights = 0.0;
        float dark = 0.0;

        [loop]
        for (int i = 0; i < SEARCH; i++)
        {
            float2 o = Spot(i, SEARCH) * REACH;
            float2 s = ShadowAtlasTexture.SampleLevel(ShadowAtlasSampler, clamp(uv + (o * scale), low, high), 0.0).zw;
            float d = -s.x - t;
            float var = max(s.y - (s.x * s.x), floorVar);
            if (d > t * perStud * 0.15)
            {
                float block = d * d / (var + (d * d));
                float height = log(1.0 + ((var + (d * d)) / (d * t))) / perStud;
                float w = block * saturate(2.0 - (length(o) / max(height * SUN, 1e-4)));
                total += w;
                heights += w * height;
                dark += block;
            }
        }

        [branch]
        if (total > 1e-3 && dark < SEARCH * 0.985)
        {
            float wide = min(heights / total * SUN, REACH) * saturate(total * 4.0);

            [branch]
            if (wide * scale.x * size.x > 0.35)
            {
                float2 grow = wide * scale;
                [loop]
                for (int j = 1; j < TAPS; j++)
                    result += ShadowAtlasTexture.SampleLevel(ShadowAtlasSampler, clamp(uv + (Spot(j, TAPS) * grow), low, high), 0.0);
                result /= TAPS;
            }
        }
    }

    return result;
}
