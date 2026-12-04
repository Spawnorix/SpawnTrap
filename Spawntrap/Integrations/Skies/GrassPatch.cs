using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static class GrassPatch
    {
        public record Option(int Value, string Label, float Patch, float Blade, float Dry, float Olive);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 0f, 0f, 0f, 0f),
            new(1, "Natural", 0.55f, 0.6f, 0.35f, 0.5f),
            new(2, "Wild", 0.85f, 0.9f, 0.6f, 0.6f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldGrass && x.Value > 0);

        private static bool IsTarget(string name) => name == "GrassFSUnified";

        private static string F(float f) => f.ToString("0.0###", CultureInfo.InvariantCulture);

        public static string Source(Option o) => $@"
cbuffer CB0 : register(b0) {{ float4 cb0[61]; }}

float Hash(float2 p) {{ return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }}

float Noise(float2 p)
{{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
}}

// v0 = the grass color Roblox computed, v1 = the host's own light-grid coordinates
float4 main(float4 c : TEXCOORD0, float4 grid : TEXCOORD1) : SV_Target
{{
    // no early returns: the graft takes the snippet's code up to its first ret
    float3 scale = cb0[21].xyz;
    bool valid = abs(scale.x) > 1e-6 && abs(scale.y) > 1e-6 && abs(scale.z) > 1e-6;

    float3 g = (grid.xyz - cb0[22].xyz) / (valid ? scale : float3(1, 1, 1));
    float3 world = float3(g.y, g.x - 6, g.z);

    float fade = valid ? saturate(1 - distance(world, cb0[11].xyz) / 260) : 0;

    float2 p = world.xz;

    // big patches: lusher / darker areas, and some dry ones
    float patch = Noise(p / 14) * 0.65 + Noise(p / 47 + 31) * 0.35;
    float dry = smoothstep(0.55, 0.85, Noise(p / 33 + 7)) * {F(o.Dry)};

    // each blade (a cell about a third of a stud) its own shade
    float blade = Hash(floor(p * 3) + 0.5) - 0.5;

    float bright = 1 + (patch - 0.5) * 0.55 * {F(o.Patch)} + blade * 0.28 * {F(o.Blade)};
    float3 tint = lerp(float3(0.93, 1.03, 0.97), float3(1.16, 1.0, 0.6), dry);       // lush green -> straw
    tint = lerp(float3(1, 1, 1), tint, {F(o.Patch)});

    // Roblox's grass is yellow-green: move it toward real foliage
    tint *= lerp(float3(1, 1, 1), float3(0.88, 0.97, 1.0), {F(o.Olive)} * (1 - dry));

    float3 x = c.rgb * lerp(float3(1, 1, 1), tint * bright, fade);
    return float4(max(x, 0), c.a);
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed) =>
            ColorGrade.GraftAll(pack, Source(option), IsTarget, out changed, keepInputs: true);
    }
}
