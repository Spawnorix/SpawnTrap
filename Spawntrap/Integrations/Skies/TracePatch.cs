namespace Spawntrap.Integrations.Skies
{
    public static class TracePatch
    {
        public record Option(int Value, string Label, int Rays, bool Far, float Strength);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0, false, 0f),
            new(1, "Light", 3, false, 0.7f),
            new(2, "Full", 4, true, 1f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldTrace && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        private static IReadOnlyList<string> Sources(Option o, bool linear) => new[] { Source(o, true, linear), Source(o, false, linear) };

        public static string Key(Option o) => string.Concat(Sources(o, false).Concat(Sources(o, true)));

        public static byte[] Apply(byte[] pack, Option o, out int changed)
        {
            D3DCompiler.Warm(Sources(o, false).Concat(Sources(o, true)));
            return ColorGrade.GraftAll(pack, Sources(o, false), RainPatch.IsSurface, out changed, linearSources: Sources(o, true));
        }

        public static string Source(Option o, bool view, bool linear) => $@"
{RainPatch.Shared(true, false, linear)}

float4 main({RainPatch.MainArgs(RainPatch.Kind.Surface, true, view)}) : SV_Target
{{
    {RainPatch.Reconstruct(RainPatch.Kind.Surface, 100f, true, view)}

    float3 V = d * trueDist;
    float3 n = normalize(cross(ddy(V), ddx(V)));
    n = dot(n, d) > 0.0 ? -n : n;
{(view ? @"
    float3 spot = (gridIn - G[22].xyz) / G[21].xyz;
    float3 lift = float3(spot.y, spot.x, spot.z) + gGridOrigin - cam - V;
    float raised = length(lift);
    n = gFromView > 0.5 && gFromGrid > 0.5 && raised > 3.0 && raised < 8.0 ? lift / raised : n;" : @"
    [flatten] if (gFromGrid > 0.5)
    {
        n = abs(dot(n, V)) > 6.0 || dot(normalize(V - (n * 6.0)), gRay) >= dot(normalize(V + (n * 6.0)), gRay) ? n : -n;
        V -= n * 6.0;
    }")}
    valid = valid && gFromGrid > 0.5 && n.x == n.x && n.y == n.y && n.z == n.z;

    float3 x = ToLight(c.rgb);
    float fade = 1.0 - smoothstep(60.0, 110.0, trueDist);
    [branch]
    if (valid && fade > 0.0)
    {{
        float3 P = cam + V;
        float3 t = normalize(abs(n.y) < 0.9 ? cross(n, float3(0.0, 1.0, 0.0)) : cross(n, float3(1.0, 0.0, 0.0)));
        float3 s = cross(n, t);
        float open = 0.0;
        float warm = 0.0;
        float3 glow = float3(0.0, 0.0, 0.0);
        [loop]
        for (int i = 0; i < {o.Rays}; i++)
        {{
            float h = sqrt(1.0 - (((float)i + 0.5) * {F(0.8f / o.Rays)}));
            float turn = (float)i * 2.3999632;
            float w = sqrt(1.0 - (h * h));
            float3 ray = (n * h) + (((t * cos(turn)) + (s * sin(turn))) * w);
            float2 a = Skylight(P + (n * 2.0) + (ray * {(o.Far ? "5.0" : "7.0")}));
            float2 b = {(o.Far ? "Skylight(P + (n * 2.0) + (ray * 14.0))" : "a")};
            float clear = smoothstep(0.0, 0.35, a.x);
            open += min(a.x, lerp(1.0, b.x, 0.8));
            warm += (a.y * 0.6) + (b.y * 0.4 * clear);
        }}
        open *= {F(1f / o.Rays)};
        warm *= {F(1f / o.Rays)};
        glow = {(o.Far ? "(Glow(P + (n * 5.0)) * 0.6) + (Glow(P + (n * 12.0)) * 0.4)" : "Glow(P + (n * 6.0))")};

        float direct = Skylight(P + (n * 3.0)).y * saturate(dot(n, -G[16].xyz) * 4.0);
        float3 light = lerp(0.62, 1.06, smoothstep(0.05, 0.75, open)).xxx;
        light += G[15].rgb * warm * (1.0 - direct) * 0.45;
        light += glow * 0.25;
        light = lerp(light, 1.0, direct * 0.7);
        x *= lerp(1.0, light, fade * {F(o.Strength)});
        c.rgb = ToHost(x);
    }}
    return c;
}}";
    }
}