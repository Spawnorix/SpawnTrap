using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static class TerrainPatch
    {
        public record Option(int Value, string Label, float Saturation, float Olive, float Brightness);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 1f, 0f, 1f),
            new(1, "Natural", 0.82f, 0.5f, 0.93f),
            new(2, "Earthy", 0.7f, 0.8f, 0.86f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldTerrain && x.Value > 0);

        private static bool IsTarget(string name) =>
            name.StartsWith("SmoothClusterFSUnified") || name.StartsWith("SmoothClusterVTFSUnified");

        private static string F(float f) => f.ToString("0.0###", CultureInfo.InvariantCulture);

        public static string Source(Option o) => $@"
float4 main(float4 c : TEXCOORD0) : SV_Target
{{
    float3 x = max(c.rgb, 0);
    float l = dot(x, float3(0.2126, 0.7152, 0.0722));
    float hi = max(x.r, max(x.g, x.b));
    float s = hi > 0 ? (hi - min(x.r, min(x.g, x.b))) / hi : 0;

    // strong colors are pulled back more than dull ones
    x = lerp(l.xxx, x, lerp(1, {F(o.Saturation)}, saturate(s * 1.5)));

    // yellow-green (green and red both well above blue) -> olive: less red, a touch less green
    float yellowGreen = saturate((min(x.r, x.g) - x.b) / max(hi, 1e-4) * 2) * saturate((x.g - x.r * 0.6) / max(hi, 1e-4) * 3);
    x *= lerp(float3(1, 1, 1), float3(0.86, 0.95, 1.0), yellowGreen * {F(o.Olive)});

    return float4(x * {F(o.Brightness)}, c.a);
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed) =>
            ColorGrade.GraftAll(pack, Source(option), IsTarget, out changed);
    }
}
