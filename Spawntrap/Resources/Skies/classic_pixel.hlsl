cbuffer CB0 : register(b0) { float4 G[61]; };
cbuffer CB5 : register(b5) { float4 W[5]; };
Texture2D DiffuseMapTexture : register(t0);
SamplerState DiffuseMapSampler : register(s0);

#define TIME (G[19].w)

struct SkyIn
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float4 colour : COLOR0;
    float3 direction : TEXCOORD1;
};

float3 sqr3(float3 x)
{
    return x * x;
}

@FUNCTIONS@

float3 Effect(float3 rgb, SkyIn i, float3 n)
{
    @EFFECT@
}

float SkyboxFace(float3 p)
{
    float3 change = abs(ddx(p)) + abs(ddy(p));
    float flat = min(change.x, min(change.y, change.z)) / max(length(p), 0.0001);
    return 1.0 - smoothstep(0.000015, 0.00006, flat);
}

float4 main(SkyIn i) : SV_Target
{
    float face = SkyboxFace(i.direction);
    float3 n = normalize(i.direction);
    float4 texel = DiffuseMapTexture.Sample(DiffuseMapSampler, i.uv);
#if VCOLOR
    float4 tint = i.colour;
#else
    float4 tint = float4(1.0, 1.0, 1.0, 1.0);
#endif
#if RGBE
    float a = texel.w * tint.w;
    float3 rgb = (a > 0.0) ? ((texel.xyz * tint.xyz) + 0.00196078442968428134918212890625) * exp2((floor(a * 255.0) * 0.125) - 16.0) : float3(0.0, 0.0, 0.0);
  #if LINEAR
    rgb = lerp(rgb, sqr3(Effect(sqrt(saturate(rgb)), i, n)), face);
  #else
    rgb = sqrt(saturate(rgb * G[20].y));
    rgb = lerp(rgb, Effect(rgb, i, n), face);
  #endif
    return float4(rgb, 1.0);
#else
    float4 c = texel * tint;
    float3 rgb = c.xyz * c.xyz;
  #if LINEAR
    rgb = lerp(rgb, sqr3(Effect(sqrt(saturate(rgb)), i, n)), face);
  #else
    rgb = sqrt(saturate(rgb * G[20].y));
    rgb = lerp(rgb, Effect(rgb, i, n), face);
  #endif
    return float4(rgb * c.w, c.w);
#endif
}
