namespace Spawntrap.Integrations.Skies
{
    public static class MirrorPatch
    {
        public const int GlossValue = 5;

        public static bool Enabled => App.Settings.Prop.WorldGloss == GlossValue;

        private static readonly (bool View, bool Env)[] Forms = { (true, true), (false, true), (true, false), (false, false) };

        private static bool IsTarget(string name) => RainPatch.IsSurface(name) && !name.StartsWith("GrassFSUnified");

        private static IReadOnlyList<string> Sources(bool linear) => Forms.Select(x => Source(x.View, x.Env, linear)).ToList();

        public static string Key() => string.Concat(Sources(false).Concat(Sources(true)));

        public static byte[] Apply(byte[] pack, out int changed)
        {
            D3DCompiler.Warm(Sources(false).Concat(Sources(true)));
            return ColorGrade.GraftAll(pack, Sources(false), IsTarget, out changed, linearSources: Sources(true));
        }

        public static string Source(bool view, bool env, bool linear) => Source(view, env, linear, MaterialPatch.Current);

        private static string Source(bool view, bool env, bool linear, MaterialPatch.Option? detail) => $@"
{RainPatch.Shared(true, env, linear)}

float3 Mirror(float3 x, float3 P, float3 n, float3 d, float4 detail)
{{
{MaterialPatch.Bend(detail)}
    float ground = smoothstep(0.7, 0.95, n.y);
    float edge = 1.0 - saturate(dot(nr, -d));
    float edge2 = edge * edge;
    float base = lerp(0.05, 0.09, ground);
    float film = min(base + ((1.0 - base) * edge2 * edge2 * edge), lerp(0.5, 0.75, ground));
{(detail is null ? "    float3 refl = reflect(d, n);" : @"    film *= lerp(0.3, 1.0, keep);
    float3 refl = reflect(d, nr);
    float under = min(dot(refl, n), 0.0);
    film *= (1.0 + under) * (1.0 + under);
    refl = normalize(refl - (n * (under * 1.05)));")}
    float3 start = P + (n * 5.0);

    float clear = 1.0;
    float3 lamps = float3(0.0, 0.0, 0.0);
    float3 walls = float3(0.0, 0.0, 0.0);
    float3 lit = float3(0.0, 0.0, 0.0);
    float3 around = Glow(start);
    float reach = 4.0;
    [loop]
    for (int i = 0; i < 5; i++)
    {{
        float3 q = start + (refl * reach);
        float2 sky = Skylight(q);
        float3 lamp = Glow(q);
        float through = lerp(smoothstep(0.02, 0.45, sky.x), 1.0, (float)i * 0.05);
        lamps += max(lamp - around, 0.0) * clear * 0.5;
        walls += ((G[15].rgb * sky.y * 0.1) + (SkyLinear(n) * sky.x * 0.12)) * clear * (1.0 - through);
        lit += lamp * clear * (1.0 - through) * 0.12;
        clear *= through;
        reach *= 1.75;
    }}

    float spread = length(fwidth(refl));
    float3 seen = (Env(refl, clamp(0.5 + (spread * 6.0){(detail is null ? "" : " + ((1.0 - keep) * 2.5)")}, 0.5, 4.0)) * clear) + (walls * Exposure()) + lit;

    float sunny = smoothstep(0.5, 0.95, Skylight(P + (n * 3.0)).y);
    float toSun = saturate(dot(refl, -G[16].xyz));
    float tight = 600.0 / (1.0 + (spread * 40.0){(detail is null ? "" : " + ((1.0 - keep) * 12.0)")});
    float glint = (pow(toSun, tight) * 5.0 * (tight / 600.0)) + (pow(toSun, 40.0) * 0.25);

    float l = dot(x, float3(0.2126, 0.7152, 0.0722));
    x = max(lerp(l.xxx, x, 1.12), 0.0) * lerp(0.84, 1.0, smoothstep(0.0, 0.6, l));
    x = lerp(x, seen, film);
    x += min(lamps * (film + 0.03), 0.5);
    x += min(G[15].rgb * glint * sunny * (film + 0.06) * Exposure(), 1.5);
    return x;
}}

float4 main({RainPatch.MainArgs(RainPatch.Kind.Surface, true, view)}{MaterialPatch.Argument(detail is not null)}) : SV_Target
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
        d = normalize(V);
    }")}
    valid = valid && n.x == n.x && n.y == n.y && n.z == n.z;
    float3 coated = ToHost(Mirror(ToLight(c.rgb), cam + V, n, d, {(detail is null ? "float4(0.0, 0.0, 0.0, 0.0)" : "detail")}));
    c.rgb = valid && all(coated == coated) ? coated : c.rgb;
    return c;
}}";
    }
}
