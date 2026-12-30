namespace Spawntrap.Integrations.Skies
{
    public static class MaterialPatch
    {
        public record Option(int Value, string Label, float Rough, float Bend, float Shade);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0f, 0f),
            new(1, "Light", 0.18f, 0.25f, 0.4f),
            new(2, "Full", 0.35f, 0.5f, 0.7f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldMaterials && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        private static string[] Sources(Option o) => new[] { Source(o, Kind.Tiled), Source(o, Kind.Mixed), Source(o, Kind.Mapped), Source(o, Kind.Plain) };

        public static string Key(Option o) => string.Concat(Sources(o)) + Bend(o);

        public static byte[] Apply(byte[] pack, Option o, out int changed)
        {
            var sources = Sources(o);
            D3DCompiler.Warm(sources);
            return ColorGrade.SpliceMaterials(pack, sources, out changed);
        }

        public static string Argument(bool on) => on ? ", float4 detail : TEXCOORD3" : "";

        public static string Bend(Option? o) => o is null ? @"
    float3 nr = n;
    float keep = 1.0;" : $@"
    float3 nr = n;
    float keep = 1.0;
    [flatten] if (dot(detail.xyz, detail.xyz) > 0.25)
    {{
        float3 bumped = dot(detail.xyz, n) < 0.0 ? -detail.xyz : detail.xyz;
        nr = normalize(lerp(n, bumped, {F(o.Bend)}));
        keep = saturate(detail.w);
    }}";

        public enum Kind { Tiled, Mixed, Mapped, Plain }

        public static string Source(Option o, Kind kind) => $@"
cbuffer CB2 : register(b2) {{ float4 M[1]; }};
{(kind is Kind.Tiled or Kind.Mixed ? @"Texture2D<float4> NormalDetailMapTexture : register(t8);
SamplerState NormalDetailMapSampler : register(s8);
Texture2D<float4> DiffuseMapTexture : register(t3);
SamplerState DiffuseMapSampler : register(s3);

float Light(float2 at, float lod)
{
    return dot(DiffuseMapTexture.SampleLevel(DiffuseMapSampler, at, lod).rgb, float3(0.3, 0.6, 0.1));
}

float High(float2 at, float lod)
{
    float2 m = NormalDetailMapTexture.SampleLevel(NormalDetailMapSampler, at, lod).xz;
    return saturate(m.x + (m.y / 31.0));
}" : kind == Kind.Mapped ? @"Texture2D<float4> SpecularMapTexture : register(t5);
SamplerState SpecularMapSampler : register(s5);" : "")}

void main(float4 first : TEXCOORD0, float4 second : TEXCOORD1, float4 n : TEXCOORD2, float4 v : TEXCOORD3, float4 rough : TEXCOORD4, float4 uv : TEXCOORD5, out float4 a : SV_Target0, out float4 b : SV_Target1)
{{
    float pocket = 0.0;
    float peak = 0.0;
{(kind is Kind.Tiled or Kind.Mixed ? $@"
    float lod = NormalDetailMapTexture.CalculateLevelOfDetail(NormalDetailMapSampler, uv.xy * {(kind == Kind.Mixed ? "1.0" : "M[0].x")});
    float high = High(first.xy, lod);
    float around = High(first.xy, lod + 3.0);
{(kind == Kind.Mixed ? @"    high = lerp(high, High(second.xy, lod), second.w);
    around = lerp(around, High(second.xy, lod + 3.0), second.w);" : "")}
    float whole = High(first.xy, 12.0);
    float real = whole < 0.995 ? 1.0 : 0.0;
    float grainLod = DiffuseMapTexture.CalculateLevelOfDetail(DiffuseMapSampler, uv.xy * {(kind == Kind.Mixed ? "1.0" : "M[0].x")});
    float shine = Light(first.xy, grainLod);
    float nearby = Light(first.xy, grainLod + 4.0);
{(kind == Kind.Mixed ? @"    shine = lerp(shine, Light(second.xy, grainLod), second.w);
    nearby = lerp(nearby, Light(second.xy, grainLod + 4.0), second.w);" : "")}
    float grain = (nearby - shine) / max(nearby, 0.05) * 3.5 * smoothstep(0.88, 0.98, whole);
    pocket = saturate((((around - high) * 1.6) + ((1.0 - high) * 0.35)) * real + max(grain, 0.0));
    peak = saturate(((high - around) * 2.5 * real) + max(-grain, 0.0));" : kind == Kind.Mapped ? @"
    float lod = SpecularMapTexture.CalculateLevelOfDetail(SpecularMapSampler, first.xy);
    float gap = SpecularMapTexture.SampleLevel(SpecularMapSampler, first.xy, lod).y - SpecularMapTexture.SampleLevel(SpecularMapSampler, first.xy, lod + 3.0).y;
    pocket = saturate(gap * 2.5);
    peak = saturate(-gap * 2.5);" : "")}
    float shaped = saturate((rough.x * (1.0 - (0.25 * peak))) + (pocket * {F(o.Rough)}));
    float open = 1.0 - (pocket * {F(o.Shade)});
    float facing = saturate(dot(n.xyz, v.xyz));
    float hidden = saturate(pow(max(facing + open, 0.001), exp2((-16.0 * shaped * shaped) - 1.0)) - 1.0 + open);
    a = float4(n.xyz, 1.0 - (pocket * {F(o.Shade)}));
    b = float4(shaped, hidden, 0.0, 0.0);
}}";
    }
}