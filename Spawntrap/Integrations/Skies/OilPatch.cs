namespace Spawntrap.Integrations.Skies
{
    public static class OilPatch
    {
        public const int GlossValue = 4;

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

float3 Coat(float3 x, float3 P, float3 n, float3 d, float4 detail)
{{
{MaterialPatch.Bend(detail)}
    float l = dot(x, float3(0.2126, 0.7152, 0.0722));
    x = max(lerp(l.xxx, x, 1.35), 0.0) * lerp(0.7, 1.0, smoothstep(0.0, 0.8, l));

    float edge = 1.0 - saturate(dot(nr, -d));
    float edge2 = edge * edge;
    float film = min(0.07 + (0.93 * edge2 * edge2 * edge), 0.55);
{(detail is null ? "    float3 refl = reflect(d, n);" : @"    film *= lerp(0.3, 1.0, keep);
    float3 refl = reflect(d, nr);
    float under = min(dot(refl, n), 0.0);
    film *= (1.0 + under) * (1.0 + under);
    refl = normalize(refl - (n * (under * 1.05)));")}

    float3 a = P + (n * 6.0) + (refl * 7.0);
    float3 b = P + (n * 6.0) + (refl * 20.0);
    float open = smoothstep(0.05, 0.6, min(Skylight(a).x, lerp(1.0, Skylight(b).x, 0.9)));
    float3 near = Lamps(a);
    float3 far = Lamps(b);
    float3 lamps = (max(near - (far * 0.3), 0.0) * 0.75) + (max(far - (near * 0.3), 0.0) * 1.2);

    float glint = pow(saturate(dot(refl, -G[16].xyz)), 700.0) * smoothstep(0.6, 0.95, Skylight(P + (n * 3.0)).y);

    x *= 1.0 - (film * open * 0.8);
    x += Env(refl, {(detail is null ? "0.5" : "clamp(0.5 + (length(fwidth(refl)) * 6.0) + ((1.0 - keep) * 2.5), 0.5, 4.0)")}) * film * open;
    x += min(lamps * (film + 0.05) * 1.1 * Exposure(), 1.5);
    x += min(G[15].rgb * glint * (film + 0.1) * 6.0 * Exposure(), 1.5);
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
    float3 coated = ToHost(Coat(ToLight(c.rgb), cam + V, n, d, {(detail is null ? "float4(0.0, 0.0, 0.0, 0.0)" : "detail")}));
    c.rgb = valid ? coated : c.rgb;
    return c;
}}";
    }
}
