#if ENV
    return rgb;
#else
    float x = (atan2(n.z, n.x) / 6.2831853) + 0.5;
    float e = n.y;
    float w = W[0].w;
    float wind = length(W[0].xz);

    float3 shown = rgb * 0.25;

    float4 band[5] = {
        float4(0.05, 0.17, TIME, 1.0),
        float4(0.22, 0.34, w * 0.05, 2.0),
        float4(0.39, 0.51, w * 0.5, 3.0),
        float4(0.56, 0.68, w * 5.0, 4.0),
        float4(0.73, 0.85, wind * 0.002, 5.0) };
    float3 tint[5] = { float3(1.0, 1.0, 1.0), float3(1.0, 0.9, 0.1), float3(0.1, 0.9, 1.0), float3(1.0, 0.2, 0.9), float3(1.0, 0.5, 0.1) };

    [unroll] for (int k = 0; k < 5; k++)
    {
        if (e > band[k].x && e < band[k].y)
        {
            float stripe = step(0.5, frac((x * 24.0) + band[k].z));
            shown = lerp(tint[k] * 0.15, tint[k], stripe);
        }
    }

    if (e > 0.9)
    {
        bool empty = all(W[0] == 0.0) && all(W[2] == 0.0);
        float steps = W[2].z;
        bool clouds = steps >= 0.0 && steps <= 64.0 && frac(steps) == 0.0 && w != 0.0;
        shown = empty ? float3(0.1, 0.3, 1.0) : (clouds ? float3(0.1, 0.9, 0.2) : float3(1.0, 0.1, 0.1));
    }

    return shown;
#endif
