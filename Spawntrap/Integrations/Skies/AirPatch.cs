namespace Spawntrap.Integrations.Skies
{
    public static class AirPatch
    {
        public record Option(int Value, string Label, int Steps, float Density, float Lamps);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0, 0f, 0f),
            new(1, "Light", 3, 0.0016f, 0.35f),
            new(2, "Full", 5, 0.003f, 0.45f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldAir && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        public static string Key(Option o) =>
            RainPatch.KeyOf((kind, grid, view, env, linear) => Source(o, kind, grid, view, linear));

        public static byte[] Apply(byte[] pack, Option o, out int changed) =>
            RainPatch.ApplyAll(pack, (kind, grid, view, env, linear) => Source(o, kind, grid, view, linear), out changed);

        public static string Source(Option o, RainPatch.Kind kind, bool grid, bool view, bool linear)
        {
            if (kind == RainPatch.Kind.Glass)
                return "float4 main(float4 c : TEXCOORD0) : SV_Target { return c; }";

            bool lit = RainPatch.UsesGrid(kind, grid);
            return $@"
{RainPatch.Shared(lit, false, linear)}

float4 main({RainPatch.MainArgs(kind, grid, view)}) : SV_Target
{{
    {RainPatch.Reconstruct(kind, 110f, grid, view)}

    float3 toSun = -G[16].xyz;
    float cosv = dot(d, toSun);
    float phase = 0.03 + (0.3 * pow(saturate(cosv), 5.0)) + (0.9 * pow(saturate(cosv), 40.0));
    float3 sun = G[15].rgb * phase;
    float3 air = float3(0.0, 0.0, 0.0);
{(lit ? $@"
    float dither = frac(52.9829189 * frac(dot(floor(pos.xy), float2(0.06711056, 0.00583715))));
    float rays = 0.0;
    float3 glow = float3(0.0, 0.0, 0.0);
    [loop]
    for (int i = 0; i < {o.Steps}; i++)
    {{
        float3 q = cam + (d * (min(dist, 90.0) * ((float)i + dither) * {F(1f / o.Steps)}));
        bool outside;
        float3 g = GridSpot(q, outside);
        rays += outside ? 0.5 : LightGridSkylightTexture.SampleLevel(LightGridSkylightSampler, g, 0.0).y;
        glow += Glow(q);
    }}
    air = ((sun * rays * Exposure()) + (glow * {F(o.Lamps)})) * {F(1f / o.Steps)};" : "    air = sun * 0.5 * Exposure();")}

    float thick = 1.0 - exp(-dist * {F(o.Density)});
    float3 x = ToLight(c.rgb);
    x = (x * (1.0 - (thick * 0.08))) + min(air * thick, 0.35);
    c.rgb = valid ? ToHost(x) : c.rgb;
    return c;
}}";
        }
    }
}