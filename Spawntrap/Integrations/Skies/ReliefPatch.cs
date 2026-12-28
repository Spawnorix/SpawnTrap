namespace Spawntrap.Integrations.Skies
{
    public static class ReliefPatch
    {
        public record Option(int Value, string Label, float Depth, int Steps, float Bumps, float Reach);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0, 1f, 0f),
            new(1, "Light", 0.07f, 5, 1.25f, 25f),
            new(2, "Full", 0.11f, 8, 1.5f, 40f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldRelief && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        public static string Key(Option o) => Source(o, false) + Source(o, true) + o.Bumps;

        public static byte[] Apply(byte[] pack, Option o, out int changed, out int deep)
        {
            D3DCompiler.Warm(new[] { Source(o, false), Source(o, true) });
            return ColorGrade.SpliceRelief(pack, Source(o, false), Source(o, true), o.Bumps, out changed, out deep);
        }

        public static string Source(Option o, bool mixed) => $@"
cbuffer CB0 : register(b0) {{ float4 G[25]; }};
cbuffer CB2 : register(b2) {{ float4 M[3]; }};
Texture2D<float4> NormalDetailMapTexture : register(t8);
SamplerState NormalDetailMapSampler : register(s8);
Texture3D<float4> LightGridSkylightTexture : register(t7);
SamplerState LightGridSkylightSampler : register(s7);
{(mixed ? @"Texture2D<float4> VariationTexture : register(t9);
SamplerState VariationSampler : register(s9);" : "")}

float High(float2 at, float lod)
{{
    float2 m = NormalDetailMapTexture.SampleLevel(NormalDetailMapSampler, at, lod).xz;
    return saturate(m.x + (m.y / 31.0));
}}

void main(float2 uv : TEXCOORD0, float3 gridIn : TEXCOORD2, float3 viewIn : TEXCOORD3, float3 normalIn : TEXCOORD4, out float4 a : SV_Target0, out float4 b : SV_Target1)
{{
    float scale = {(mixed ? "1.0" : "M[0].x")};
    float2 dx = ddx(uv);
    float2 dy = ddy(uv);
    float3 px = -ddx(viewIn);
    float3 py = -ddy(viewIn);
    float lod = NormalDetailMapTexture.CalculateLevelOfDetail(NormalDetailMapSampler, uv * scale);
    float2 move = float2(0.0, 0.0);
{(mixed ? @"    float pick = VariationTexture.Sample(VariationSampler, uv * M[2].w).x * 8.0;
    move = sin((floor(pick) + step(0.5, frac(pick))) * float2(3.0, 7.0));" : "")}
    a = float4(uv, 1.0, 0.0);
    b = float4(dx, dy) * scale;

    float dist = length(viewIn);
    float3 d = -viewIn / max(dist, 1e-4);
    float3 n = normalize(normalIn);
    n = dot(n, d) > 0.0 ? -n : n;
    float facing = dot(n, -d);
    float fade = (1.0 - smoothstep({F(o.Reach * 0.5f)}, {F(o.Reach)}, dist)) * smoothstep(0.04, 0.2, facing);
    float3 r1 = cross(py, n);
    float3 r2 = cross(n, px);
    float det = dot(px, r1);

    [branch]
    if (fade > 0.0 && abs(det) > 1e-10 && High(uv, 12.0) < 0.995)
    {{
        float3 slope = (d + (n * facing)) / max(facing, 0.3);
        float2 way = ((dot(slope, r1) * dx) + (dot(slope, r2) * dy)) / det * {F(o.Depth)} * scale * fade;
        float2 start = (uv * scale) + move;

        float deep = 0.0;
        float last = 0.0;
        float gap = 1.0 - High(start, lod);
        float lastGap = gap;
        [loop]
        for (int i = 0; i < {o.Steps}; i++)
        {{
            if (deep >= gap)
                break;
            last = deep;
            lastGap = gap;
            deep += {F(1f / o.Steps)};
            gap = 1.0 - High(start + (way * deep), lod);
        }}
        float before = max(lastGap - last, 0.0);
        float after = max(deep - gap, 0.0);
        deep = lerp(last, deep, before / max(before + after, 1e-4));

        float shade = 1.0 - (0.45 * deep * deep);
        float3 toSun = -G[16].xyz;
        float up = dot(n, toSun);
        [branch]
        if (up > 0.03 && deep > 0.05)
        {{
            float3 lean = (toSun - (n * up)) / max(up, 0.25);
            float2 out2 = ((dot(lean, r1) * dx) + (dot(lean, r2) * dy)) / det * {F(o.Depth)} * scale;
            float2 at = start + (way * deep);
            float block = 0.0;
            [loop]
            for (int j = 1; j <= 3; j++)
            {{
                float rise = deep * (float)j * 0.3;
                block = max(block, High(at + (out2 * rise), lod) - (1.0 - deep + rise));
            }}
            bool outside = any(abs(gridIn - G[23].xyz) >= G[24].xyz);
            float sunny = outside ? 1.0 : LightGridSkylightTexture.SampleLevel(LightGridSkylightSampler, gridIn.yzx, 0.0).y;
            shade *= 1.0 - (saturate(block * 5.0) * 0.5 * sunny);
        }}

        a.xy = uv + (way * deep / scale);
        a.z = sqrt(lerp(1.0, shade, fade));
    }}
}}";
    }
}