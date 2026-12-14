namespace Spawntrap.Integrations.Skies
{
    public static class SnowPatch
    {
        public record Option(int Value, string Label, float Chance, float Bright, float Cover, float Haze);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0f, 0f, 0f),
            new(1, "Light", 0.3f, 0.8f, 0.36f, 0.0015f),
            new(2, "Snow", 0.5f, 0.9f, 0.5f, 0.0025f),
            new(3, "Heavy", 0.75f, 1f, 0.68f, 0.004f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldSnow3D && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        private const float Reach = 90f;

        private static string GroundCall(Option o, RainPatch.Kind kind) => kind == RainPatch.Kind.Surface
            ? $@"c.rgb = Settle(c.rgb, P, n, d, trueDist, {F(o.Cover)}, 1.0);"
            : "";

        private static string WeatherCall(Option o, RainPatch.Kind kind) => kind == RainPatch.Kind.Sky
            ? ""
            : $@"c.rgb = Chill(c.rgb);
    c.rgb = lerp(c.rgb, SnowAir(d), (1.0 - exp(-trueDist * {F(o.Haze)})) * (valid ? 1.0 : 0.0));";

        public static string Key(Option o) =>
            Source(o, RainPatch.Kind.Surface, true, true) + Source(o, RainPatch.Kind.Surface, true) + Source(o, RainPatch.Kind.Surface, false) + Source(o, RainPatch.Kind.Water, true) + Source(o, RainPatch.Kind.Water, false)
            + Source(o, RainPatch.Kind.Sky, false) + Source(o, RainPatch.Kind.Glass, false);

        public static string Source(Option o, RainPatch.Kind kind, bool grid, bool view = false) => $@"
{RainPatch.Shared(grid)}

float3 H3(float3 p)
{{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}}

float3 SnowAir(float3 d)
{{
    return saturate((SkyTone(d) * 1.08) + 0.05);
}}

float3 Chill(float3 col)
{{
    float l = dot(col, float3(0.2126, 0.7152, 0.0722));
    return lerp(l.xxx, col, 0.85) * float3(0.96, 0.99, 1.04);
}}

float3 LightAt(float3 p, float3 n, float2 sky)
{{
    float3 toSun = -G[16].xyz;
    return G[32].rgb + (sky.x * G[33].rgb) + (G[15].rgb * saturate(dot(n, toSun)) * sky.y) + Lamps(p);
}}

float Drift(float2 xz, float grainFade)
{{
    float big = VNoise(xz / 9.0);
    float mid = VNoise((xz / 3.3) + 3.1);
    float grain = lerp(VNoise((xz / 1.1) + 7.7), 0.5, grainFade);
    return (big * 0.55) + (mid * 0.30) + (grain * 0.15);
}}

float3 Settle(float3 col, float3 P, float3 n, float3 d, float viewDist, float cover, float open)
{{
    float up = smoothstep(0.5, 0.9, n.y) * open;
    [branch]
    if (up > 0.0)
    {{
        float2 xz = P.xz;
        float grainFade = smoothstep(40.0, 120.0, viewDist);
        float h = Drift(xz, grainFade);
        float edge = 1.0 - cover;
        float depth = saturate((h - edge) / 0.22);
        float lie = smoothstep(0.0, 0.3, depth) * up;

        float3 above = P + (n * 3.0);
        float2 sky = float2(1.0, 1.0);
        float3 snow = sqrt(saturate(LightAt(above, n, sky) * 0.85 * G[20].y));

        [branch]
        if (viewDist < 20.0 && sky.y > 0.0)
        {{
            float3 cellp = floor(P * 9.0);
            float3 tilt = float3(H1(cellp + 17.0), H1(cellp + 23.0), H1(cellp + 41.0)) - 0.5;
            float3 facet = normalize(n + (tilt * 1.4));
            float mirror = dot(reflect(d, facet), -G[16].xyz);
            float glint = smoothstep(0.990, 0.999, mirror) * (1.0 - smoothstep(8.0, 20.0, viewDist));
            snow += glint * 0.8 * sky.y;
        }}

        float e = 0.3;
        float hx = Drift(xz + float2(e, 0.0), grainFade);
        float hz = Drift(xz + float2(0.0, e), grainFade);
        float steep = 1.6 + (2.0 * depth);
        float3 slope = normalize(float3(-(hx - h) / e * steep, 1.0, -(hz - h) / e * steep));
        float3 toSun = -G[16].xyz;
        toSun = toSun.y > 0.05 ? toSun : float3(0.0, 1.0, 0.0);
        float shade = 0.78 + (0.30 * (saturate(dot(slope, toSun)) - saturate(toSun.y)));
        shade *= 0.82 + (0.18 * smoothstep(0.0, 0.7, depth));
        snow *= shade;

        col = lerp(col, snow, lie * 0.97);
    }}
    return col;
}}

float Flakes(float3 o, float3 d, float dist, float cell, int steps, float seed, float tick, float pixA, float chance, float size, float3 sun, inout float3 lit)
{{
    float2 ro = o.xz;
    float2 rd = d.xz;
    rd = float2(abs(rd.x) < 1e-5 ? 1e-5 : rd.x, abs(rd.y) < 1e-5 ? 1e-5 : rd.y);
    float2 at = floor(ro / cell);
    float2 st = sign(rd);
    float2 tDelta = abs(cell / rd);
    float2 tMax = (((at + max(st, 0.0)) * cell) - ro) / rd;
    float hd2 = dot(rd, rd);
    float gap = cell * 0.9;
    float keep = 1.0;
    float reach = dist + cell;

    [loop]
    for (int i = 0; i < steps; i++)
    {{
        float2 centre = (at + 0.5) * cell;
        float t = dot(centre - ro, rd) / hd2;

        [branch]
        if (t > 0.3 && t < reach)
        {{
            float y = (o.y + (d.y * t)) / gap;
            float slot0 = floor(y);
            float slot1 = slot0 + (frac(y) < 0.5 ? -1.0 : 1.0);

            [unroll]
            for (int k = 0; k < 2; k++)
            {{
                float slot = k == 0 ? slot0 : slot1;
                float3 id = float3(at, slot + (seed * 31.0));
                float beat = (tick * 0.35) + H1(id + 0.37);
                id.z += floor(beat) * 11.3;

                [branch]
                if (H1(id + 9.9) < chance)
                {{
                    float3 h = H3(id + 2.2);
                    float3 home = float3((at.x + 0.2 + (0.6 * h.x)) * cell, (slot + 0.2 + (0.6 * h.y)) * gap, (at.y + 0.2 + (0.6 * h.z)) * cell);

                    float sway = cell * 0.14;
                    float th = dot(home - o, d);
                    float bound = (sway * 1.1) + (2.5 * max(1.85 * size, max(th, 0.0) * pixA * 0.7));
                    [branch]
                    if (length(o + (d * th) - home) < bound)
                    {{
                        float age = frac(beat);
                        float life = smoothstep(0.0, 0.2, age) * (1.0 - smoothstep(0.7, 1.0, age));

                        float3 g = H3(id + 8.1);
                        float swing = (tick * (0.45 + (0.35 * g.x))) + (g.y * 6.2831853);
                        float heading = g.x * 6.2831853;
                        float side = sin(swing);
                        float3 q = home + float3(cos(heading) * side * sway, -cos(swing * 2.0) * sway * 0.3, sin(heading) * side * sway);

                        float tq = dot(q - o, d);
                        float big = g.z;
                        float r = (0.45 + (1.4 * big * big * big)) * size;
                        float width = max(r, tq * pixA * 0.7);
                        float blur = 1.0 - smoothstep(0.6, 2.5, tq);
                        float soft = width * (1.0 + (1.5 * blur));
                        float hd = length(o + (d * tq) - q);
                        float w = smoothstep(soft, soft * 0.35 * (1.0 - blur), hd) * (r / width) * (r / width) * (width / soft) * life * step(0.3, tq) * step(tq, dist);

                        [branch]
                        if (w > 0.0005)
                        {{
                            float2 sky = Skylight(q);
                            w *= Shelter(sky.x);
                            keep *= 1.0 - w;
                            lit += w * (Lamps(q) + (sun * sky.y));
                        }}
                    }}
                }}
            }}
        }}

        if (min(tMax.x, tMax.y) > reach)
            break;

        if (tMax.x < tMax.y) {{ tMax.x += tDelta.x; at.x += st.x; }}
        else {{ tMax.y += tDelta.y; at.y += st.y; }}
    }}

    return keep;
}}

float4 main({RainPatch.MainArgs(kind, grid, view)}) : SV_Target
{{
    {RainPatch.Reconstruct(kind, Reach, grid, view)}

    float tick = Pace(G[19].w) * 60.0;
    {RainPatch.SurfaceCall(kind)}
    {GroundCall(o, kind)}
    {WeatherCall(o, kind)}

    float3 view = d;
    float3 toSun = -G[16].xyz;
    float3 sun = G[15].rgb * ((pow(saturate(dot(view, toSun)), 6.0) * 0.8) + 0.35) * saturate((toSun.y * 5.0) + 0.2);
    float pixA = 2.0 * G[50].y / max(length(G[1].xyz), 1e-4);
    float chance = {F(o.Chance)};

    float3 lit = float3(0.0, 0.0, 0.0);
    float keep = Flakes(cam, d, dist, 1.5, 6, 1.0, tick, pixA, chance, 0.045, sun, lit);
    keep *= Flakes(cam, d, dist, 4.0, 6, 2.0, tick * 0.9, pixA, chance, 0.06, sun, lit);
    keep *= Flakes(cam, d, dist, 9.0, 4, 3.0, tick * 0.8, pixA, chance, 0.08, sun, lit);

    float flakes = 1.0 - keep;
    float3 glow = (lit / max(flakes, 1e-3)) * 0.8;
    float3 tint = saturate(sqrt(saturate(((SkyLinear(view) * 1.7) + glow) * G[20].y)) + 0.08);
    c.rgb = lerp(c.rgb, tint, saturate(flakes * {F(o.Bright)} * 1.4));

    return c;
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed)
        {
            byte[] result = ColorGrade.GraftAll(pack, new[] { Source(option, RainPatch.Kind.Surface, true, true), Source(option, RainPatch.Kind.Surface, true), Source(option, RainPatch.Kind.Surface, false) }, RainPatch.IsSurface, out int surfaces);
            result = ColorGrade.GraftAll(result, new[] { Source(option, RainPatch.Kind.Water, true), Source(option, RainPatch.Kind.Water, false) }, RainPatch.IsWater, out int water);
            result = ColorGrade.GraftAll(result, Source(option, RainPatch.Kind.Sky, false), RainPatch.IsSky, out int skies);
            result = ColorGrade.GraftAll(result, Source(option, RainPatch.Kind.Glass, false), RainPatch.IsGlass, out int glass);
            changed = surfaces + water + skies + glass;
            return result;
        }
    }
}
