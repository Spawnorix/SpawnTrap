cbuffer CB0 : register(b0) { float4 G[61]; };
cbuffer CB1 : register(b1) { float4 P[18]; };

Texture2D Texture0Texture : register(t0);
SamplerState Texture0Sampler : register(s0);
#if BLUR
Texture2D Texture1Texture : register(t1);
SamplerState Texture1Sampler : register(s1);
#endif
#if FXCOMP
Texture2D Texture2Texture : register(t2);
SamplerState Texture2Sampler : register(s2);
#endif
#if BLOOM || FXCOMP
Texture2D Texture3Texture : register(t3);
SamplerState Texture3Sampler : register(s3);
#endif

#define TIME (G[19].w)

#if LINEAR
#define ENERGY(k) (k)
#else
#define ENERGY(k) sqrt(k)
#endif

struct PostIn
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
};

float3 CasLoad(int2 p, int2 last)
{
    return saturate(Texture0Texture.Load(int3(clamp(p, int2(0, 0), last), 0)).rgb);
}

float3 CasFilter(float2 uv, float sharpness)
{
    uint w, h;
    Texture0Texture.GetDimensions(w, h);
    int2 last = int2(w, h) - 1;
    int2 sp = int2(uv * float2(w, h));

    float3 b = CasLoad(sp + int2( 0, -1), last);
    float3 d = CasLoad(sp + int2(-1,  0), last);
    float3 e = CasLoad(sp, last);
    float3 f = CasLoad(sp + int2( 1,  0), last);
    float3 h2 = CasLoad(sp + int2( 0,  1), last);

    float3 mn = min(min(min(d, e), f), min(b, h2));
    float3 mx = max(max(max(d, e), f), max(b, h2));

    float3 rcpM = 1.0 / max(mx, 1.0 / 65536.0);
    float3 amp = saturate(min(mn, 1.0 - mx) * rcpM);

    amp = sqrt(amp);

    float peak = -1.0 / lerp(8.0, 5.0, saturate(sharpness));
    float wG = amp.g * peak;

    float rcpWeight = 1.0 / (1.0 + 4.0 * wG);
    return saturate((b * wG + d * wG + f * wG + h2 * wG + e) * rcpWeight);
}

float3 RobloxCurve(float3 x)
{
    float3 top = x * (P[6].xxx * x + P[6].yyy);
    float3 bottom = x * (P[6].xxx * x + P[6].zzz) + P[6].www;
    return top / bottom * P[7].xxx;
}

static const float3x3 AgxInset =
{
    0.842479062253094, 0.0423282422610123, 0.0423756549057051,
    0.0784335999999992, 0.878468636469772, 0.0784336,
    0.0792237451477643, 0.0791661274605434, 0.879142973793104
};

static const float3x3 AgxOutset =
{
    1.19687900512017, -0.0528968517574562, -0.0529716355144438,
    -0.0980208811401368, 1.15190312990417, -0.0980434501171241,
    -0.0990297440797205, -0.0989611768448433, 1.15107367264116
};

float3 AgxContrast(float3 x)
{
    float3 x2 = x * x;
    float3 x4 = x2 * x2;
    return 15.5 * x4 * x2 - 40.14 * x4 * x + 31.96 * x4 - 6.868 * x2 * x + 0.4298 * x2 + 0.1191 * x - 0.00232;
}

float3 AgxCurve(float3 x, float power, float saturation)
{
    const float minEv = -12.47393;
    const float maxEv = 4.026069;

    x = mul(max(x, 1e-10), AgxInset);
    x = clamp(log2(x), minEv, maxEv);
    x = (x - minEv) / (maxEv - minEv);
    x = AgxContrast(x);

    x = pow(max(x, 0.0), power);
    float luma = dot(x, float3(0.2126, 0.7152, 0.0722));
    x = luma + saturation * (x - luma);

    return max(mul(x, AgxOutset), 0.0);
}

float3 AcesCurve(float3 x)
{
    x *= 0.6;
    x = saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14));
    return pow(x, 1.0 / 2.2);
}

float3 ToneCurve(float3 x)
{
#if TONE == 0
    return RobloxCurve(x);
#else
    #if TONE == 3
        float3 ours = AcesCurve(x);
        float ourGrey = AcesCurve(0.18.xxx).g;
    #else
        #if TONE == 2
            #define AGX_LOOK 1.35, 1.4
        #elif TONE == 4
            #define AGX_LOOK 1.3, 1.15
        #else
            #define AGX_LOOK 1.0, 1.0
        #endif
        float3 ours = AgxCurve(x, AGX_LOOK);
        float ourGrey = AgxCurve(0.18.xxx, AGX_LOOK).g;
    #endif
    float robloxGrey = saturate(RobloxCurve(0.18.xxx).g);
    float s = robloxGrey * (1.0 - ourGrey) / max(ourGrey * (1.0 - robloxGrey), 1e-4);
    s = clamp(s, 0.5, 3.0);
    return s * ours / (1.0 + (s - 1.0) * ours);
#endif
}

uint Hash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352d;
    x ^= x >> 15; x *= 0x846ca68b;
    x ^= x >> 16;
    return x;
}

#if HAS_GLOW
float3 ShapeGlow(float3 b)
{
    float l = max(dot(b, float3(0.2126, 0.7152, 0.0722)), 0);
    b *= l * l / (l * l + GLOWKNEE * GLOWKNEE + 1e-6);
    float lb = dot(b, float3(0.2126, 0.7152, 0.0722));
    return max(lerp(lb.xxx, b, GLOWSAT), 0);
}
#endif

float4 main(PostIn input) : SV_Target
{
    float2 uv = input.uv;

#if HAS_SHARP
    float3 c = CasFilter(uv, SHARP);
#else
    float3 c = Texture0Texture.Sample(Texture0Sampler, uv).rgb;
#endif

#if HAS_CHROMA
    uint cw, ch;
    Texture0Texture.GetDimensions(cw, ch);
    float2 shift = (uv - 0.5) * CHROMA;
    shift.x *= min(1.0, (16.0 / 9.0) * ch / max(cw, 1u));
    c.r = Texture0Texture.Sample(Texture0Sampler, uv + shift).r;
    c.b = Texture0Texture.Sample(Texture0Sampler, uv - shift).b;
#endif

#if NEON
    float glow = max(max(max(c.y, c.x), c.z) - P[11].y, 0) * P[11].x * 3.3;
#endif

    float3 hdr;

#if FXCOMP
    float2 fxUv = min(uv, P[13].xy);
    float3 fx = Texture2Texture.Sample(Texture2Sampler, fxUv).rgb;
    float3 bloom = Texture3Texture.Sample(Texture3Sampler, min(uv, P[13].zw)).rgb;
    #if HAS_GLOW
        bloom = ShapeGlow(bloom);
    #endif
    #if HAS_BLOOMK
        bloom *= ENERGY(BLOOMK);
    #endif
    #if HAS_RAYSK
        fx *= ENERGY(RAYSK);
    #endif
    #if LINEAR
        hdr = c * c * 4 + bloom;
        hdr = fx * P[5].w + hdr;
    #else
        fx *= P[5].w;
        bloom = bloom * bloom * 4;
        hdr = c * c * 4 + bloom;
        hdr = fx * fx + hdr;
    #endif
#elif BLOOM
    float3 bloom = Texture3Texture.Sample(Texture3Sampler, min(uv, P[13].zw)).rgb;
    #if NEON
        bloom = c * glow * 2 + bloom;
    #endif
    #if HAS_GLOW
        bloom = ShapeGlow(bloom);
    #endif
    #if HAS_BLOOMK
        bloom *= ENERGY(BLOOMK);
    #endif
    #if LINEAR
        hdr = c * c * 4 + bloom;
    #else
        bloom = bloom * bloom * 4;
        hdr = c * c * 4 + bloom;
    #endif
#else
    hdr = c * c * 4;
#endif

#if BLUR
    float3 blurred = Texture1Texture.Sample(Texture1Sampler, min(uv, P[12].zw)).rgb;
    #if HAS_BLURK
        hdr = saturate(P[5].x * BLURK) * (blurred * blurred * 4 - hdr) + hdr;
    #else
        hdr = P[5].x * (blurred * blurred * 4 - hdr) + hdr;
    #endif
#endif

    float3 toned = ToneCurve(hdr);

    float3 graded;
    graded.x = dot(toned, P[2].xyz) + P[2].w;
    graded.y = dot(toned, P[3].xyz) + P[3].w;
    graded.z = dot(toned, P[4].xyz) + P[4].w;
#if HAS_CCK
    graded = lerp(toned, graded, CCK);
#endif

    [branch] if (P[8].x < 1.0)
    {
        float2 d;
        d.x = 0.5 - P[8].y;
        d.y = 0.5;
        d -= uv;
        graded *= saturate((dot(d, d) - P[8].x) * -20.0);
    }

#if HAS_GRAIN
    uint2 px = uint2(input.position.xy);
    uint seed = Hash(px.x + Hash(px.y + Hash(asuint(TIME))));
    float noise = (seed & 0xffff) / 65535.0 - 0.5;
    float luma = dot(saturate(graded), float3(0.2126, 0.7152, 0.0722));
    graded += noise * GRAIN * (1.0 - abs(luma * 2.0 - 1.0) * 0.6);
#endif

    return float4(graded, 1.0);
}
