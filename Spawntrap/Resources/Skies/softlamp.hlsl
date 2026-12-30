cbuffer CB0 : register(b0) { float4 G[54]; };
Texture2D<float4> ShadowAtlasTexture : register(t1);
SamplerState ShadowAtlasSampler : register(s1);

float2 Spot(int i, float count)
{
    float s, c;
    sincos(i * 2.39996323, s, c);
    return float2(c, s) * sqrt(i / count);
}

float4 main(float4 pos : TEXCOORD0, float4 r0 : TEXCOORD1, float4 r1 : TEXCOORD2, float4 r3 : TEXCOORD3, float4 base : TEXCOORD4, float4 info : TEXCOORD5, float4 kind : TEXCOORD6) : SV_Target
{
    float2 size;
    ShadowAtlasTexture.GetDimensions(size.x, size.y);

    float away = max(dot(r3, pos), 1e-3);
    float2 uv = float2(dot(r0, pos), dot(r1, pos)) / away;
    float axis = max(dot(r3.xyz, r3.xyz), 1e-6);
    float2 middle = float2(dot(r0.xyz, r3.xyz), dot(r1.xyz, r3.xyz)) / axis;
    float2 lens = float2(length(r0.xyz - (middle.x * r3.xyz)), length(r1.xyz - (middle.y * r3.xyz)));
    float reach = min(REACH / away, 0.15);
    float4 result = base;

    [branch]
    if (away > 0.3 && info.y > 0.0 && reach * lens.x * size.x > 1.0)
    {
        float2 edge = max(lens - (1.5 / size), 0.0);
        float2 low = kind.w > 0.5 ? min(middle - edge, uv) : 0.0;
        float2 high = kind.w > 0.5 ? max(middle + edge, uv) : 1.0;

        float warp = max(G[52].w, 0.01);
        float perStud = max(2.0 * info.x * warp, 1e-5);
        float t = exp(-warp * ((away * 2.0 * info.x) - 1.0));
        float floorVar = warp * G[53].y * t;
        floorVar = max(floorVar * floorVar, 1e-7 * t * t);

        float total = 0.0;
        float wides = 0.0;
        float dark = 0.0;

        [loop]
        for (int i = 0; i < SEARCH; i++)
        {
            float2 o = Spot(i, SEARCH) * reach;
            float2 s = ShadowAtlasTexture.SampleLevel(ShadowAtlasSampler, clamp(uv + (o * lens), low, high), 0.0).zw;
            float d = -s.x - t;
            float var = max(s.y - (s.x * s.x), floorVar);
            if (d > t * perStud * 0.1)
            {
                float block = d * d / (var + (d * d));
                float height = log(1.0 + ((var + (d * d)) / (d * t))) / perStud;
                float near = max(away - height, away * 0.08);
                float wide = min(LAMP * ((1.0 / near) - (1.0 / away)), reach);
                float w = block * saturate(2.0 - (length(o) / max(wide, 1e-5)));
                total += w;
                wides += w * wide;
                dark += block;
            }
        }

        [branch]
        if (total > 1e-3 && dark < SEARCH * 0.985)
        {
            float2 grow = wides / total * saturate(total * 1.5) * lens;

            [branch]
            if (grow.x * size.x > 0.35)
            {
                [loop]
                for (int j = 1; j < TAPS; j++)
                    result += ShadowAtlasTexture.SampleLevel(ShadowAtlasSampler, clamp(uv + (Spot(j, TAPS) * grow), low, high), 0.0);
                result /= TAPS;
            }
        }
    }

    return result;
}
