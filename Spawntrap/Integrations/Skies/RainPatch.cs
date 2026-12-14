using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static class RainPatch
    {
        public record Option(int Value, string Label, float Chance, float Opacity, float Puddles, float Ripples, float Haze, float Dark);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0f, 0f, 0f, 0f, 1f),
            new(1, "Light", 0.22f, 0.26f, 0.25f, 0.35f, 0.0012f, 0.8f),
            new(2, "Rain", 0.4f, 0.32f, 0.4f, 0.6f, 0.002f, 0.68f),
            new(3, "Heavy", 0.65f, 0.38f, 0.55f, 0.85f, 0.003f, 0.56f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldRain3D && x.Value > 0);

        internal static bool IsWater(string name) => name.StartsWith("SmoothWaterFSUnified");

        internal static bool IsSurface(string name)
        {
            if (name.StartsWith("DefaultUnified"))
                return name.Contains("FS") && !name.Contains("Transparent") && !name.Contains("Glass") && !name.Contains("Forcefield")
                    && !name.Contains("InGui") && !name.Contains("Depth") && !name.Contains("Shadow");

            return name.StartsWith("SmoothClusterFSUnified") || name.StartsWith("SmoothClusterVTFSUnified")
                || name.StartsWith("GrassFSUnified") || name == "SlimFS";
        }

        internal static bool IsGlass(string name) =>
            name.StartsWith("DefaultUnified") && name.Contains("FS") && (name.Contains("Transparent") || name.Contains("Glass"))
            && !name.Contains("InGui") && !name.Contains("Depth") && !name.Contains("Shadow");

        internal static bool IsSky(string name) =>
            (name.StartsWith("SkyFS") || name.StartsWith("SkyLinear") || name.StartsWith("SkyRGBE") || name.StartsWith("AdvSky"))
            && name.EndsWith("FS") && !name.Contains("Env");

        internal static string F(float f) => f.ToString("0.0###", CultureInfo.InvariantCulture);

        public enum Kind { Surface, Water, Sky, Glass }

        private static string GroundCall(Option o, Kind kind) => kind switch
        {
            Kind.Surface => $"c.rgb = Ground(c.rgb, P, n, d, trueDist, tick, {F(o.Puddles)}, 0.9, {F(o.Ripples)}, open, 1.0);",
            Kind.Water => $"c.rgb = Ground(c.rgb, P, n, d, trueDist, tick, 0.0, 1.0, {F(o.Ripples * 1.3f)}, open, 0.0);",
            _ => ""
        };

        internal static string SurfaceCall(Kind kind) => kind is Kind.Surface or Kind.Water
            ? @"float3 V = d * trueDist;
    float3 P = cam + V;
    float3 n = normalize(cross(ddy(V), ddx(V)));
    n = dot(n, d) > 0.0 ? -n : n;
    [flatten] if (gFromGrid > 0.5 && gFromView < 0.5)
    {
        P -= n * 6.0;
        V = P - cam;
        trueDist = length(V);
        d = V / max(trueDist, 1e-4);
        dist = min(dist, trueDist);
    }
    float open = valid ? GroundOpen(P, n) : 1.0;"
            : "";

        private static string GridFunctions(bool grid) => grid
            ? @"Texture3D<float4> LightMapTexture : register(t6);
SamplerState LightMapSampler : register(s6);
Texture3D<float4> LightGridSkylightTexture : register(t7);
SamplerState LightGridSkylightSampler : register(s7);

static float3 gGridOrigin = float3(0.0, 0.0, 0.0);

float3 GridSpot(float3 p, out bool outside)
{
    p -= gGridOrigin;
    float3 g = (float3(p.y, p.x, p.z) * G[21].xyz) + G[22].xyz;
    outside = any(abs(g - G[23].xyz) >= G[24].xyz);
    return g.yzx;
}

float2 Skylight(float3 p)
{
    bool outside;
    float3 g = GridSpot(p, outside);
    float2 s = LightGridSkylightTexture.SampleLevel(LightGridSkylightSampler, g, 0.0).xy;
    return outside ? float2(1.0, 1.0) : s;
}

float3 Lamps(float3 p)
{
    bool outside;
    float3 g = GridSpot(p, outside);
    float4 l = LightMapTexture.SampleLevel(LightMapSampler, g, 0.0);
    return outside ? float3(0.0, 0.0, 0.0) : (l.rgb * (l.a * 120.0));
}"
            : @"static float3 gGridOrigin = float3(0.0, 0.0, 0.0);
float2 Skylight(float3 p) { return float2(1.0, 1.0); }
float3 Lamps(float3 p) { return float3(0.0, 0.0, 0.0); }";

        private static string WeatherCall(Option o, Kind kind) => kind == Kind.Sky
            ? ""
            : $"c.rgb = lerp(c.rgb, SkyTone(d), (1.0 - exp(-trueDist * {F(o.Haze)})) * (valid ? 1.0 : 0.0));";

        private static string FlashCall(Kind kind) => kind == Kind.Sky
            ? ""
            : "c.rgb += gFlash * float3(0.70, 0.78, 1.0) * (0.10 + (0.45 * c.rgb));";

        internal static string Shared(bool grid) => $@"
cbuffer CB0 : register(b0) {{ float4 G[51]; }};

{GridFunctions(grid)}

float Shelter(float sky) {{ return smoothstep(0.1, 0.35, sky); }}

float GroundOpen(float3 P, float3 n)
{{
    float3 at = P + (n * 3.0);
    float sky = max(Skylight(at).x, Skylight(at + float3(0.0, 4.0, 0.0)).x);
    return smoothstep(0.03, 0.14, sky);
}}

float H1(float3 p)
{{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}}

float Pace(float clock)
{{
    float c = min(saturate(clock), 0.999);
    return (0.65 * asin(c)) + (0.175 * log((1.0 + c) / (1.0 - c))) + (0.1 * log(max(c, 0.0001) + 0.06));
}}

float3 Solve(float2 ndc, float w)
{{
    float3 a = G[0].xyz, b = G[1].xyz, c = G[3].xyz;
    float3 r = float3(ndc.x * w, ndc.y * w, w);
    float3 bc = cross(b, c), ca = cross(c, a), ab = cross(a, b);
    return ((bc * r.x) + (ca * r.y) + (ab * r.z)) / dot(a, bc);
}}

float VNoise(float2 p)
{{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - (2.0 * f));
    float a = H1(float3(i, 0.0));
    float b = H1(float3(i + float2(1.0, 0.0), 0.0));
    float c = H1(float3(i + float2(0.0, 1.0), 0.0));
    float e = H1(float3(i + 1.0, 0.0));
    return lerp(lerp(a, b, f.x), lerp(c, e, f.x), f.y);
}}

static float gFlash = 0.0;
static float gFromGrid = 0.0;
static float gFromView = 0.0;

float3 SkyLinear(float3 d)
{{
    return G[18].w != 0.0 ? G[19].rgb : lerp(G[31].rgb, G[30].rgb, saturate(d.y * 1.588));
}}

float3 SkyTone(float3 d)
{{
    return sqrt(saturate(SkyLinear(d) * G[20].y)) + (gFlash * float3(0.70, 0.78, 1.0) * 0.35);
}}
";

        internal static string Reconstruct(Kind kind, float reach, bool grid = false, bool view = false) => $@"
    float2 ndc = float2((pos.x * G[50].x * 2.0) - 1.0, 1.0 - (pos.y * G[50].y * 2.0));
    float3 cam = G[11].xyz;
    bool relative = abs(G[3].w) <= abs(dot(G[3].xyz, cam) + G[3].w);
    gGridOrigin = relative ? cam : float3(0.0, 0.0, 0.0);

    float w1 = max(pos.w, 1e-6);
    float w2 = 1.0 / w1;
    float zc = relative ? G[2].w : dot(G[2].xyz, cam) + G[2].w;
    float3 v1 = Solve(ndc, w1);
    float3 v2 = Solve(ndc, w2);
    float e1 = abs(((dot(G[2].xyz, v1) + zc) / w1) - pos.z);
    float e2 = abs(((dot(G[2].xyz, v2) + zc) / w2) - pos.z);
    float3 v = e1 <= e2 ? v1 : v2;

    float dist = length(v);
    float3 d = v / max(dist, 1e-4);
    float trueDist = dist;
    dist = {(kind == Kind.Sky ? F(reach) : kind == Kind.Glass ? "0.0" : $"min(dist, {F(reach)})")};
    bool valid = dist == dist && d.x == d.x && d.y == d.y && d.z == d.z;
    dist = valid ? dist : 0.0;
    d = valid ? d : float3(0.0, -1.0, 0.0);
{(UsesGrid(kind, grid) ? $@"
    float3 gScale = G[21].xyz;
    [branch]
    if (abs(gScale.x) > 1e-6 && abs(gScale.y) > 1e-6 && abs(gScale.z) > 1e-6)
    {{
        float3 q = (gridIn - G[22].xyz) / gScale;
        float3 vg = float3(q.y, q.x, q.z) + gGridOrigin - cam;
        float lg = length(vg);
        [branch]
        if (lg == lg && lg > 1e-4 && lg < 1e6)
        {{
            trueDist = lg;
            d = vg / lg;
            dist = min(lg, {F(reach)});
            valid = true;
            gFromGrid = 1.0;
        }}
    }}" : "")}
{(UsesGrid(kind, grid) && view ? $@"
    float3 vv = -viewIn;
    float lv = length(vv);
    [branch]
    if (lv == lv && lv > 1e-4 && lv < 1e6)
    {{
        trueDist = lv;
        d = vv / lv;
        dist = min(lv, {F(reach)});
        valid = true;
        gFromView = 1.0;
    }}" : "")}";

        internal static bool UsesGrid(Kind kind, bool grid) => grid && kind is Kind.Surface or Kind.Water;

        internal static string MainArgs(Kind kind, bool grid, bool view = false) => UsesGrid(kind, grid)
            ? (view ? "float4 c : TEXCOORD0, float3 gridIn : TEXCOORD1, float3 viewIn : TEXCOORD2, float4 pos : SV_Position" : "float4 c : TEXCOORD0, float3 gridIn : TEXCOORD1, float4 pos : SV_Position")
            : "float4 c : TEXCOORD0, float4 pos : SV_Position";

        public static string Key(Option o, bool storm = false) =>
            Source(o, Kind.Surface, storm, true, true) + Source(o, Kind.Surface, storm, true) + Source(o, Kind.Surface, storm, false) + Source(o, Kind.Water, storm, true) + Source(o, Kind.Water, storm, false)
            + Source(o, Kind.Sky, storm, false) + Source(o, Kind.Glass, storm, false);

        public static string Source(Option o, Kind kind, bool storm, bool grid, bool view = false) => $@"
{Shared(grid)}

float Layer(float3 o, float3 d, float dist, float cell, int steps, float seed, float tick, float pixA, float chance, float3 sun, inout float3 lit)
{{
    float2 ro = o.xz;
    float2 rd = d.xz;
    rd = float2(abs(rd.x) < 1e-5 ? 1e-5 : rd.x, abs(rd.y) < 1e-5 ? 1e-5 : rd.y);
    float2 at = floor(ro / cell);
    float2 st = sign(rd);
    float2 tDelta = abs(cell / rd);
    float2 tMax = (((at + max(st, 0.0)) * cell) - ro) / rd;
    float hd2 = dot(rd, rd);
    float period = cell * 1.7;
    float keep = 1.0;

    [loop]
    for (int i = 0; i < steps; i++)
    {{
        float3 id = float3(at, seed);
        float2 q = (at + 0.15 + (0.7 * float2(H1(id), H1(id + 3.1)))) * cell;
        float t = dot(q - ro, rd) / hd2;

        float hd = length(ro + (rd * t) - q);
        float width = max(0.012, t * pixA * 0.8);
        [branch]
        if (t > 0.6 && t < dist && hd < width)
        {{
            float cover = saturate(1.0 - (hd / width)) * (0.012 / width) * saturate((t - 0.6) * 0.7);

            float u = ((o.y + (d.y * t)) / period) + H1(id + 7.7);
            float3 sid = float3(at, floor(u) + (seed * 17.0));
            float beat = tick + H1(sid + 0.37);
            sid.z += floor(beat) * 13.7;
            float age = frac(beat);
            float life = smoothstep(0.0, 0.15, age) * (1.0 - smoothstep(0.35, 1.0, age));

            float len = (0.8 + (0.9 * H1(sid + 5.1))) / period;
            float y0 = H1(sid + 2.2) * (1.0 - len);
            float g = (frac(u) - y0) / len;
            float shape = smoothstep(0.0, 0.25, g) * (1.0 - smoothstep(0.55, 1.0, g));
            float on = H1(sid + 9.9) < chance ? 1.0 : 0.0;
            float w = cover * shape * life * on;

            [branch]
            if (w > 0.0005)
            {{
                float3 q = o + (d * t);
                q.x -= q.y * 0.12;
                float2 sky = Skylight(q);
                w *= Shelter(sky.x);
                keep *= 1.0 - w;
                lit += w * (Lamps(q) + (sun * sky.y));
            }}
        }}

        if (min(tMax.x, tMax.y) > dist)
            break;

        if (tMax.x < tMax.y) {{ tMax.x += tDelta.x; at.x += st.x; }}
        else {{ tMax.y += tDelta.y; at.y += st.y; }}
    }}

    return keep;
}}

float SHash1(float x) {{ return frac(sin(x * 127.1) * 43758.5453); }}
float SHash2(float2 p) {{ return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }}

float StormFlash()
{{
    float clock = G[19].w;
    float c = min(saturate(clock), 0.999);
    float pace = (0.65 * asin(c)) + (0.175 * log((1.0 + c) / (1.0 - c))) + (0.2 * log(max(c, 0.0001)));
    float seed = SHash2(floor(G[11].xz / 48.0));
    float drive = pace * 1.34;
    float beat = floor(drive + seed);
    float age = frac(drive + seed);
    float pick = step(0.55, SHash1(beat + 4.2));
    float swell = sin(3.14159265 * saturate(age / 0.45));
    return pick * swell * swell * (0.45 + (0.55 * smoothstep(0.35, 0.90, clock)));
}}

float3 Walls(float3 col, float3 P, float3 n, float3 d, float viewDist, float tick, float darken, float wall)
{{
    float3 skyCol = SkyTone(reflect(d, n));
    float cosv = saturate(dot(n, -d));
    float fresnel = 0.02 + (0.98 * pow(1.0 - cosv, 5.0));

    col = lerp(col, pow(max(col, 0.0), 1.25) * darken, wall * 0.85);
    col += skyCol * fresnel * 0.3 * wall;

    float near = 1.0 - smoothstep(5.0, 18.0, viewDist);
    [branch]
    if (near > 0.0)
    {{
        float2 across = normalize(float2(-n.z, n.x) + float2(1e-5, 0.0));
        float h = dot(P.xz, across) * 2.5;
        float lane = floor(h);
        float wobble = sin((P.y * 1.7) + (H1(float3(lane, 0.0, 61.0)) * 6.28)) * 0.13;
        float on = H1(float3(lane, 0.0, 63.0)) < 0.55 ? 1.0 : 0.0;
        float film = smoothstep(0.07, 0.02, abs(frac(h + wobble) - 0.5)) * on * near * wall;
        float shimmer = 0.55 + (0.45 * sin((P.y * 9.0) + (tick * 2.0) + (lane * 1.7)));
        col *= 1.0 - (0.22 * film);
        col += ((skyCol * 0.6) + 0.05) * film * (0.35 + (0.65 * fresnel)) * shimmer;
    }}
    return col;
}}

float3 Ground(float3 col, float3 P, float3 n, float3 d, float viewDist, float tick, float puddles, float darken, float ripples, float open, float walls)
{{
    float wall = (1.0 - smoothstep(0.35, 0.65, abs(n.y))) * (1.0 - smoothstep(60.0, 110.0, viewDist)) * open * walls;
    [branch]
    if (wall > 0.0)
        col = Walls(col, P, n, d, viewDist, tick, darken, wall);

    float flat = smoothstep(0.75, 0.95, n.y) * (1.0 - smoothstep(90.0, 140.0, viewDist)) * open;
    float2 xz = P.xz;

    [branch]
    if (flat > 0.0)
    {{
    float slopeX = 0.0, slopeZ = 0.0, splash = 0.0;
    [branch]
    if (flat > 0.0 && viewDist < 35.0)
    {{
        float2 g = xz / 0.8;
        float2 base = floor(g - 0.5);
        [unroll]
        for (int j = 0; j <= 1; j++)
        {{
            [unroll]
            for (int i = 0; i <= 1; i++)
            {{
                float2 cell = base + float2(i, j);
                float3 id = float3(cell, 41.0);
                float beat = (tick * 0.3) + H1(id);
                float age = frac(beat);
                id.z += floor(beat) * 7.3;
                float on = H1(id + 1.7) < ripples ? 1.0 : 0.0;

                float2 v = g - (cell + 0.2 + (0.6 * float2(H1(id + 2.9), H1(id + 4.1))));
                float r = length(v);
                [branch]
                if (on > 0.0 && (abs(r - (age * 0.85)) < 0.45 || r < 0.35))
                {{
                    float k = (r - (age * 0.85)) * 16.0;
                    float wave = sin(k * 3.14159) * exp(-k * k * 0.35) * (1.0 - age) * (1.0 - age);
                    float2 dir = v / max(r, 1e-4);
                    slopeX += dir.x * wave;
                    slopeZ += dir.y * wave;
                    float R = 0.02 + (age * 1.1);
                    float rw = (r - R) / 0.022;
                    float spikes = 0.55 + (0.45 * sin((atan2(v.y, v.x) * 7.0) + (H1(id + 6.3) * 6.28)));
                    float crown = exp(-rw * rw) * spikes * (1.0 - smoothstep(0.03, 0.16, age));
                    slopeX += dir.x * crown * 2.0;
                    slopeZ += dir.y * crown * 2.0;
                    splash += crown;
                }}
            }}
        }}
        float near = 1.0 - smoothstep(20.0, 35.0, viewDist);
        slopeX *= near;
        slopeZ *= near;
        splash *= near;
    }}

    float pn = (VNoise(xz / 11.0) * 0.65) + (VNoise((xz / 3.3) + 7.3) * 0.35);
    float puddle = smoothstep(1.0 - puddles, 1.0 - puddles + 0.07, pn) * flat;
    float soaked = smoothstep(1.0 - puddles - 0.16, 1.0 - puddles, pn) * flat * step(darken, 0.99);

    [branch]
    if (viewDist < 20.0)
    {{
        float2 mq = xz * 2.3;
        float m0 = VNoise(mq);
        float microX = VNoise(mq + float2(0.15, 0.0)) - m0;
        float microZ = VNoise(mq + float2(0.0, 0.15)) - m0;
        slopeX += microX * 0.9 * (1.0 - smoothstep(8.0, 20.0, viewDist));
        slopeZ += microZ * 0.9 * (1.0 - smoothstep(8.0, 20.0, viewDist));
    }}

    float3 nr = normalize(float3(-slopeX * 0.3, 1.0, -slopeZ * 0.3));
    float3 refl = reflect(d, nr);
    float cosv = saturate(dot(nr, -d));
    float fresnel = 0.02 + (0.98 * pow(1.0 - cosv, 5.0));
    float3 skyCol = SkyTone(refl);


    float3 wetCol = pow(max(col, 0.0), 1.3) * darken;
    col = lerp(col, wetCol, saturate(flat + (soaked * 0.5)));
    col *= lerp(1.0, 0.8, soaked);
    float3 water = (col * 0.55 * (1.0 - fresnel)) + (skyCol * fresnel);
    col = lerp(col, water, puddle);
    col += (skyCol * 0.45) * (abs(slopeX) + abs(slopeZ)) * 0.05 * (1.0 - puddle) * flat;
    col += ((skyCol * 0.5) + 0.06) * saturate(splash) * 0.7 * flat;
    }}
    return col;
}}

float3 Mood(float3 col, float dark)
{{
    float l = dot(col, float3(0.2126, 0.7152, 0.0722));
    float glow = smoothstep(0.8, 1.8, max(col.r, max(col.g, col.b)));
    float3 g = lerp(l.xxx, col, 0.62) * float3(0.93, 0.97, 1.04) * dark;
    return lerp(g, col, glow);
}}


float3 StormSky(float3 d)
{{
    float2 q = d.xz / (max(d.y, 0.0) + 0.12);
    float n = (VNoise(q * 1.3) * 0.55) + (VNoise((q * 3.1) + 4.2) * 0.3) + (VNoise((q * 7.7) + 1.3) * 0.15);
    float3 base = SkyTone(d);
    return base * lerp(1.08, 0.62, saturate(d.y * 1.6)) * (0.78 + (0.4 * n));
}}

float4 main({MainArgs(kind, grid, view)}) : SV_Target
{{
    {Reconstruct(kind, 140f, grid, view)}

    gFlash = {(storm ? "StormFlash()" : "0.0")};
    float tick = Pace(G[19].w) * 60.0;
    {SurfaceCall(kind)}
    {GroundCall(o, kind)}
    {WeatherCall(o, kind)}
    {FlashCall(kind)}

    float3 view = d;
    float3 toSun = -G[16].xyz;
    float3 sun = G[15].rgb * ((pow(saturate(dot(view, toSun)), 8.0) * 1.6) + 0.12) * saturate((toSun.y * 5.0) + 0.2);

    float3 o = cam;
    o.x += o.y * 0.12;
    d.x += d.y * 0.12;
    float pixA = 2.0 * G[50].y / max(length(G[1].xyz), 1e-4);
    float chance = {F(o.Chance)};

    float3 lit = float3(0.0, 0.0, 0.0);
    float keep = Layer(o, d, dist, 1.4, 7, 1.0, tick, pixA, chance, sun, lit);
    keep *= Layer(o, d, dist, 3.5, 6, 2.0, tick * 0.9, pixA, chance, sun, lit);
    keep *= Layer(o, d, dist, 9.0, 5, 3.0, tick * 0.8, pixA, chance, sun, lit);

    float drops = 1.0 - keep;
    float3 glow = (lit / max(drops, 1e-3)) * 0.6;
    float3 tint = saturate(sqrt(saturate(((SkyLinear(view) * 1.32) + glow) * G[20].y)) + (gFlash * float3(0.70, 0.78, 1.0) * 0.4) + 0.06);
    float shine = dot(sqrt(saturate(glow * G[20].y)), float3(0.2126, 0.7152, 0.0722));
    float a = drops * {F(o.Opacity)} * 1.6 * (1.0 - (0.8 * smoothstep(0.5, 0.9, -view.y))) * (1.0 + (1.5 * shine));
    c.rgb = lerp(c.rgb, tint, saturate(a));

    return c;
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed, bool storm = false)
        {
            byte[] result = ColorGrade.GraftAll(pack, new[] { Source(option, Kind.Surface, storm, true, true), Source(option, Kind.Surface, storm, true), Source(option, Kind.Surface, storm, false) }, IsSurface, out int surfaces);
            result = ColorGrade.GraftAll(result, new[] { Source(option, Kind.Water, storm, true), Source(option, Kind.Water, storm, false) }, IsWater, out int water);
            result = ColorGrade.GraftAll(result, Source(option, Kind.Sky, storm, false), IsSky, out int skies);
            result = ColorGrade.GraftAll(result, Source(option, Kind.Glass, storm, false), IsGlass, out int glass);
            changed = surfaces + water + skies + glass;
            return result;
        }
    }
}
