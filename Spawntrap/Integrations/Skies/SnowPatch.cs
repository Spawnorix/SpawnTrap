namespace Spawntrap.Integrations.Skies
{
    public static class SnowPatch
    {
        public record Option(int Value, string Label, float Chance, float Bright, float Cover, float Haze);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0f, 0f, 0f),
            new(1, "Light", 0.3f, 0.75f, 0.34f, 0.0011f),
            new(2, "Snow", 0.55f, 0.85f, 0.62f, 0.0021f),
            new(3, "Heavy", 0.85f, 0.95f, 0.9f, 0.0036f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldSnow3D && x.Value > 0);

        private static string F(float f) => RainPatch.F(f);

        private const float Reach = 90f;

        private static string GroundCall(Option o, RainPatch.Kind kind) => kind == RainPatch.Kind.Surface
            ? $@"x = Settle(x, P, n, d, trueDist, {F(o.Cover)}, open);"
            : "";

        private static string WeatherCall(Option o, RainPatch.Kind kind) => kind == RainPatch.Kind.Sky
            ? ""
            : $@"x = Chill(x);
    float gust = 1.0 + (0.45 * sin((cam.x + (d.x * trueDist)) * 0.021 + (2.0 * sin(((cam.z + (d.z * trueDist)) * 0.016) + (tick * 0.02)))));
    x = lerp(x, Cap(SkyLight(d), 0.4) + 0.01, (1.0 - exp(-trueDist * {F(o.Haze)} * gust)) * (valid ? 0.7 : 0.0));";

        public static string Key(Option o) =>
            RainPatch.KeyOf((kind, grid, view, env, linear) => Source(o, kind, grid, view, linear));

        public static string Source(Option o, RainPatch.Kind kind, bool grid, bool view = false, bool linear = false) => $@"
{RainPatch.Shared(grid, false, linear)}

float3 Chill(float3 x)
{{
    float l = dot(x, float3(0.2126, 0.7152, 0.0722));
    return lerp(l.xxx, x, 0.86) * float3(0.93, 0.98, 1.07);
}}

float3 Cap(float3 x, float most)
{{
    float l = dot(x, float3(0.2126, 0.7152, 0.0722));
    return x * (most / sqrt((most * most) + (l * l)));
}}

float3 Settle(float3 x, float3 P, float3 n, float3 d, float viewDist, float cover, float open)
{{
    float up = smoothstep(0.45, 0.85, n.y) * open * smoothstep(3.0, 6.5, viewDist);
    [branch]
    if (up > 0.0)
    {{
        float2 xz = P.xz;
        float2 wind = float2((xz.x * 0.88) + (xz.y * 0.47), (xz.y * 0.88) - (xz.x * 0.47));
        float near = 1.0 - smoothstep(35.0, 90.0, viewDist);
        float3 big = Bump(wind / float2(23.0, 10.0));
        float3 mid = Bump(float2((wind.x / 6.1) + (big.x * 1.3), wind.y / 2.9) + 3.1);
        float crest = smoothstep(0.3, 0.7, big.x) * near;
        float3 rip = Bump(float2((wind.x / 3.6) + (mid.x * 1.1), (wind.y / 0.95) + (big.x * 5.0) + (mid.x * 1.6)));

        float level = (big.x * 0.55) + (mid.x * 0.3) + ((rip.x - 0.5) * 0.13 * crest);
        float height = (big.x * 0.5) + (mid.x * 0.36) + (rip.x * 0.14);
        float2 grade = (big.yz * float2(0.07, 0.16)) + (mid.yz * float2(0.08, 0.17)) + (rip.yz * float2(0.04, 0.15) * crest);
        grade = float2((grade.x * 0.88) - (grade.y * 0.47), (grade.x * 0.47) + (grade.y * 0.88));

        float close = 1.0 - smoothstep(12.0, 34.0, viewDist);
        float grit = 0.5;
        [branch]
        if (close > 0.0)
        {{
            float3 fine = Bump((xz * 2.7) + 7.7);
            float3 dust = Bump((xz * 11.0) + 1.9);
            level += (((fine.x - 0.5) * 0.12) + ((dust.x - 0.5) * 0.05)) * close;
            grade += ((fine.yz * 0.07) + (dust.yz * 0.035)) * close;
            grit = lerp(0.5, dust.x, close);
        }}

        float depth = level + 0.075 - (1.0 - cover);
        float pack = smoothstep(0.0, 0.22, depth);
        float veil = saturate((depth + 0.24) * 2.4) * (0.35 + (0.5 * grit));
        float lie = lerp(veil, 1.0, pack) * up;

        float3 bent = normalize(n + (float3(-grade.x, 0.0, -grade.y) * (1.4 + (0.8 * pack))));
        float3 above = P + (n * 3.0);
        float2 sky = max(Skylight(above), Skylight(above + float3(0.0, 4.0, 0.0)));
        float3 toSun = -G[16].xyz;
        float3 key = normalize(float3(toSun.x, max(toSun.y, 0.35), toSun.z) + float3(0.02, 0.0, 0.01));
        float relief = max(1.0 + (dot(bent.xz - n.xz, key.xz) * 1.15), 0.35);
        float hollow = lerp(0.74, 1.0, smoothstep(0.25, 0.6, height));
        float shade = saturate(((1.0 - hollow) * 1.6) + ((1.0 - relief) * 0.9));
        float sunlit = saturate((dot(bent, toSun) * 0.9) + 0.1) * lerp(0.15, 1.0, sky.y);

        float3 light = G[32].rgb + (sky.x * G[33].rgb) + (G[15].rgb * sunlit) + (Lamps(above) * 0.6);
        light = lerp(light, dot(light, float3(0.2126, 0.7152, 0.0722)).xxx, 0.55);
        float3 snow = Cap(light * Exposure(), 0.6);
        snow *= lerp(float3(1.0, 1.0, 1.0), float3(0.80, 0.92, 1.10), shade) * hollow * relief * (1.0 - (0.07 * (1.0 - grit)));

        float worn = smoothstep(0.6, 0.78, (Bump((xz / 8.3) + 41.0).x * 0.7) + (mid.x * 0.3)) * (1.0 - (0.5 * crest));
        snow *= lerp(float3(1.0, 1.0, 1.0), float3(0.80, 0.85, 0.90), worn * 0.45);

        float spark = 1.0 - smoothstep(12.0, 28.0, viewDist);
        [branch]
        if (spark > 0.0 && sky.y > 0.1)
        {{
            float3 g = H3(floor(P * 14.0) + 17.0);
            float3 facet = normalize(bent + ((g - 0.5) * 1.5));
            float glint = smoothstep(0.985, 0.999, dot(reflect(d, facet), toSun));
            snow += min(glint * G[15].rgb * Exposure() * spark * sky.y * pack, 0.6);
        }}

        x = lerp(x, snow, lie * 0.97);
    }}
    return x;
}}

void Flakes(float3 o, float3 d, float dist, float gap, int planes, float cell, float size, float seed, float tick, float pixA, float chance, float3 sun, inout float keep, inout float3 lit)
{{
    float3 a = abs(d);
    bool high = a.y > max(a.x, a.z);
    bool side = a.x > a.z;
    float3 oh = high ? o.yxz : (side ? o.xzy : o.zxy);
    float3 dh = high ? d.yxz : (side ? d.xzy : d.zxy);
    float inv = 1.0 / dh.x;
    float way = inv > 0.0 ? 1.0 : -1.0;
    float k = floor(oh.x / gap) + (inv > 0.0 ? 1.0 : 0.0);
    float tag = seed + (high ? 90.0 : (side ? 50.0 : 0.0));
    float fall = high ? 0.0 : 1.0;

    [loop]
    for (int i = 0; i < planes; i++)
    {{
        float away = abs((k * gap) - oh.x);
        float t = ((k * gap) - oh.x) * inv;
        if (t > dist)
            break;

        float2 p = (oh.yz + (dh.yz * t)) / cell;
        float2 spot = floor(p);
        float3 h = H3(float3(spot + (k * float2(3.7, 1.9)), tag + (k * 0.31)));

        [branch]
        if (h.z < chance && t > 0.9)
        {{
            float beat = (tick * (0.75 + (0.35 * h.x))) + (h.y * 9.0);
            float turn = floor(beat);
            float age = beat - turn;
            float3 g = H3(float3(spot + (turn * 2.3), tag + (k * 0.77) + 7.0));
            float3 r = H3(float3(spot.yx + (turn * 1.7), tag + (k * 0.53) + 29.0));

            float2 at = high ? float2(0.36, 0.36) + (0.28 * g.xy) : float2(0.3 + (0.4 * g.x), 0.12 + (0.3 * g.y));
            float tail = fall * cell * (0.22 + (0.2 * r.y));

            float2 v = (p - spot - at) * cell;
            v.x -= v.y * 0.16 * fall;
            float back = clamp(v.y, 0.0, tail);
            v.y -= back;
            float trail = 1.0 - (0.85 * (back / max(tail, 1e-3)));
            float2 along = v - (dh.yz * dot(v, dh.yz));
            float gone = dot(v, dh.yz) * dh.x;
            float hd2 = dot(along, along) + (gone * gone);

            float flake = size * (0.45 + (1.15 * r.z * r.z));
            float blur = saturate((3.2 - t) * 0.45);
            float wide = max(flake * (1.0 + (1.1 * blur)), t * pixA * 0.8);

            [branch]
            if (hd2 < wide * wide)
            {{
                float2 turnd;
                sincos(r.y * 6.28, turnd.x, turnd.y);
                float2 e = float2(dot(v, turnd), (v.x * turnd.y) - (v.y * turnd.x));
                float sharp = saturate((flake / (t * pixA)) - 1.5);
                float shape = lerp(1.0, 0.62 + (0.38 * abs(turnd.x)), sharp);
                float lump = 1.0 + (0.22 * sharp * sin((e.x * 3.1 / flake) + (r.x * 6.0)) * sin((e.y * 3.7 / flake) + (r.y * 6.0)));
                float rr = sqrt(max(hd2, dot(e, e * float2(1.0, 1.0 / (shape * shape))) * step(0.01, sharp))) / (wide * lump);
                float soft = lerp(0.45, 0.05, blur) * saturate(sharp + 0.3);
                float ratio = saturate(flake / wide);
                float life = saturate(age * 6.0) * saturate((1.0 - age) * 1.8);
                float w = (1.0 - smoothstep(soft, 1.0, rr)) * ratio * ratio * life * trail * trail * saturate(((float)planes) - (away / gap)) * saturate((t - 0.9) * 0.9);

                [branch]
                if (w > 0.002)
                {{
                    float2 sky = Skylight(o + (d * t));
                    w *= Shelter(sky.x);
                    keep *= 1.0 - w;
                    lit += w * (Lamps(o + (d * t)) + (sun * sky.y));
                }}
            }}
        }}

        k += way;
    }}
}}

float4 main({RainPatch.MainArgs(kind, grid, view)}) : SV_Target
{{
    {RainPatch.Reconstruct(kind, Reach, grid, view)}

    float tick = Pace(G[19].w) * 60.0;
    float3 x = ToLight(c.rgb);
    {RainPatch.SurfaceCall(kind)}
    {GroundCall(o, kind)}
    {WeatherCall(o, kind)}

    float3 view = d;
    float3 toSun = -G[16].xyz;
    float glare = saturate(dot(view, toSun));
    glare *= glare * glare;
    float3 sun = G[15].rgb * ((glare * glare * 0.8) + 0.35) * saturate((toSun.y * 5.0) + 0.2);
    float pixA = 2.0 * G[50].y / max(length(G[1].xyz), 1e-4);
    float chance = {F(o.Chance)};

    float3 lit = float3(0.0, 0.0, 0.0);
    float keep = 1.0;
    Flakes(cam, d, dist, 1.5, 4, 0.75, 0.024, 1.0, tick, pixA, chance, sun, keep, lit);
    Flakes(cam, d, dist, 4.0, 5, 1.05, 0.034, 2.0, tick * 0.95, pixA, chance, sun, keep, lit);
    Flakes(cam, d, dist, 13.0, 4, 1.9, 0.06, 3.0, tick * 0.9, pixA, chance, sun, keep, lit);

    float flakes = 1.0 - keep;
    [branch]
    if (flakes > 0.0)
    {{
        float3 glow = (lit / max(flakes, 1e-3)) * 0.8 * Exposure();
        float3 tint = (SkyLight(float3(view.x, abs(view.y) + 0.2, view.z)) * 1.5) + glow + 0.03;
        tint = Cap(tint, 0.9);
        x = lerp(x, tint, saturate(flakes * {F(o.Bright)}));
    }}

    c.rgb = ToHost(x);
    return c;
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed) =>
            RainPatch.ApplyAll(pack, (kind, grid, view, env, linear) => Source(option, kind, grid, view, linear), out changed);
    }
}
